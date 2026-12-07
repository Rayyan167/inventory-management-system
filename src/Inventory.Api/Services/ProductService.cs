using System.Linq.Expressions;
using Inventory.Api.Data;
using Inventory.Api.DTOs;
using Inventory.Api.Exceptions;
using Inventory.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Services;

/// <summary>
/// Business logic for products: listing (search / filter / sort / paging), details, create, edit, delete.
/// Stock changes after creation are NOT done here - see StockService.
/// </summary>
public class ProductService
{
    private readonly AppDbContext _db;

    public ProductService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Converts a Product into a ProductDto INSIDE the SQL query.
    /// Because it is an Expression (not a normal method), EF Core can read it and translate it to SQL,
    /// so only the needed columns are selected and Category.Name / the movement count come from a JOIN
    /// and a sub-query instead of extra round trips. Shared with StockService and DashboardService.
    /// </summary>
    public static readonly Expression<Func<Product, ProductDto>> ToDto = p => new ProductDto
    {
        Id = p.Id,
        Name = p.Name,
        Sku = p.Sku,
        Description = p.Description,
        UnitPrice = p.UnitPrice,
        StockQuantity = p.StockQuantity,
        MinimumStockThreshold = p.MinimumStockThreshold,
        IsLowStock = p.StockQuantity <= p.MinimumStockThreshold,
        CategoryId = p.CategoryId,
        CategoryName = p.Category!.Name,
        MovementCount = p.StockMovements.Count,
        CreatedAt = p.CreatedAt,
        UpdatedAt = p.UpdatedAt
    };

    public async Task<PagedResult<ProductDto>> GetProductsAsync(ProductQueryParameters parameters)
    {
        // IQueryable = a query that has NOT run yet. Every Where/OrderBy below is added to the
        // same SQL statement, so filtering, sorting and paging all happen in the database.
        IQueryable<Product> query = _db.Products.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            string search = parameters.Search.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(search) || p.Sku.ToLower().Contains(search));
        }

        if (parameters.CategoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == parameters.CategoryId.Value);
        }

        if (parameters.LowStockOnly)
        {
            query = query.Where(p => p.StockQuantity <= p.MinimumStockThreshold);
        }

        query = ApplySorting(query, parameters.SortBy, parameters.SortDirection);

        // Two queries: COUNT(*) for the pagination metadata, then one page of rows (LIMIT / OFFSET).
        int totalCount = await query.CountAsync();

        List<ProductDto> items = await query
            .Skip((parameters.Page - 1) * parameters.PageSize)
            .Take(parameters.PageSize)
            .Select(ToDto)
            .ToListAsync();

        return PagedResult<ProductDto>.Create(items, parameters.Page, parameters.PageSize, totalCount);
    }

    /// <summary>All products whose stock is at or below their minimum threshold, most urgent first.</summary>
    public async Task<List<ProductDto>> GetLowStockAsync()
    {
        return await _db.Products
            .AsNoTracking()
            .Where(p => p.StockQuantity <= p.MinimumStockThreshold)
            .OrderBy(p => p.StockQuantity)
            .ThenBy(p => p.Name)
            .Select(ToDto)
            .ToListAsync();
    }

    public async Task<ProductDto> GetByIdAsync(int id)
    {
        ProductDto? product = await _db.Products
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ToDto)
            .FirstOrDefaultAsync();

        return product ?? throw AppException.NotFound($"Product {id} was not found.");
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest request)
    {
        await EnsureCategoryExistsAsync(request.CategoryId!.Value);

        string sku = NormalizeSku(request.Sku);
        await EnsureSkuIsUniqueAsync(sku, excludeProductId: null);

        DateTime now = DateTime.UtcNow;
        var product = new Product
        {
            StockQuantity = request.StockQuantity, // the ONLY place stock is set without stock-in/out
            CreatedAt = now,
            UpdatedAt = now
        };
        CopyRequestToEntity(request, product, sku);

        _db.Products.Add(product);

        // Opening stock is recorded as a normal StockIn movement, so the history always
        // explains the current quantity: sum(in) - sum(out) == StockQuantity.
        if (request.StockQuantity > 0)
        {
            _db.StockMovements.Add(new StockMovement
            {
                Product = product, // EF Core fills in ProductId after the product is inserted
                Type = StockMovementType.StockIn,
                Quantity = request.StockQuantity,
                PreviousQuantity = 0,
                NewQuantity = request.StockQuantity,
                Note = "Opening stock",
                CreatedAt = now
            });
        }

        // ONE SaveChangesAsync = ONE database transaction: the product and its opening movement
        // are saved together or not at all.
        await _db.SaveChangesAsync();

        return await GetByIdAsync(product.Id);
    }

    /// <summary>
    /// Edits the descriptive fields of a product. StockQuantity is never changed here
    /// (UpdateProductRequest does not even have that property).
    /// </summary>
    public async Task<ProductDto> UpdateAsync(int id, UpdateProductRequest request)
    {
        // Tracked (no AsNoTracking) so EF Core can detect which properties we change.
        Product product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id)
                          ?? throw AppException.NotFound($"Product {id} was not found.");

        await EnsureCategoryExistsAsync(request.CategoryId!.Value);

        string sku = NormalizeSku(request.Sku);
        await EnsureSkuIsUniqueAsync(sku, excludeProductId: id);

        CopyRequestToEntity(request, product, sku);
        product.UpdatedAt = DateTime.UtcNow;

        // EF Core generates an UPDATE containing only the changed columns, plus "WHERE xmin = ..."
        // because Version is a concurrency token.
        await _db.SaveChangesAsync();

        return await GetByIdAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        Product product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id)
                          ?? throw AppException.NotFound($"Product {id} was not found.");

        // Stock movements are an audit trail and are never deleted (DeleteBehavior.Restrict).
        // So only a product that never had any stock movement can be deleted.
        bool hasMovements = await _db.StockMovements.AnyAsync(m => m.ProductId == id);
        if (hasMovements)
        {
            throw AppException.Conflict(
                $"Product '{product.Name}' has stock movement history and cannot be deleted. " +
                "Stock history is kept for auditing.");
        }

        _db.Products.Remove(product);
        await _db.SaveChangesAsync();
    }

    // ---------- Helpers ----------

    private static IQueryable<Product> ApplySorting(IQueryable<Product> query, string sortBy, string sortDirection)
    {
        bool descending = sortDirection.Equals("desc", StringComparison.OrdinalIgnoreCase);

        // The DTO's [RegularExpression] already rejected unknown values with 400, so the default
        // branch is only reached for "name". ThenBy(Id) makes the order stable, which paging needs:
        // without it, rows with the same price could appear on two pages or on none.
        IOrderedQueryable<Product> ordered = sortBy.ToLower() switch
        {
            "price" => descending ? query.OrderByDescending(p => p.UnitPrice) : query.OrderBy(p => p.UnitPrice),
            "stock" => descending ? query.OrderByDescending(p => p.StockQuantity) : query.OrderBy(p => p.StockQuantity),
            "createdat" => descending ? query.OrderByDescending(p => p.CreatedAt) : query.OrderBy(p => p.CreatedAt),
            _ => descending ? query.OrderByDescending(p => p.Name) : query.OrderBy(p => p.Name)
        };

        return descending ? ordered.ThenByDescending(p => p.Id) : ordered.ThenBy(p => p.Id);
    }

    private async Task EnsureCategoryExistsAsync(int categoryId)
    {
        bool exists = await _db.Categories.AnyAsync(c => c.Id == categoryId);
        if (!exists)
        {
            // 400, not 404: the URL is fine, the request body refers to something invalid.
            throw new AppException($"Category {categoryId} does not exist.");
        }
    }

    private async Task EnsureSkuIsUniqueAsync(string sku, int? excludeProductId)
    {
        bool exists = await _db.Products.AnyAsync(p =>
            p.Sku == sku && (excludeProductId == null || p.Id != excludeProductId));

        if (exists)
        {
            throw AppException.Conflict($"A product with SKU '{sku}' already exists.");
        }
    }

    private static string NormalizeSku(string sku)
    {
        return sku.Trim().ToUpperInvariant();
    }

    private static void CopyRequestToEntity(ProductRequestBase request, Product product, string sku)
    {
        // The "!" is safe: [Required] on the DTO guarantees these values were sent.
        product.Name = request.Name.Trim();
        product.Sku = sku;
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        product.UnitPrice = request.UnitPrice!.Value;
        product.MinimumStockThreshold = request.MinimumStockThreshold;
        product.CategoryId = request.CategoryId!.Value;
    }
}
