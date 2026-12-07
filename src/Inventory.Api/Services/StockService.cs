using System.Linq.Expressions;
using Inventory.Api.Data;
using Inventory.Api.DTOs;
using Inventory.Api.Exceptions;
using Inventory.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Services;

/// <summary>
/// The heart of the project: every change to a product's stock after it was created goes through here.
///
/// Three guarantees:
///   1. Stock can never become negative (checked here, and by a CHECK constraint in the database).
///   2. Every change writes a StockMovement, and the product update + the movement are saved in
///      ONE SaveChangesAsync call = ONE database transaction (both are saved, or neither).
///   3. Two simultaneous requests cannot both use the same stock ("overselling"), thanks to
///      optimistic concurrency on Product.Version (PostgreSQL xmin) plus a small retry loop.
/// </summary>
public class StockService
{
    /// <summary>How many times we try again after losing a race with another request.</summary>
    public const int MaxAttempts = 3;

    private readonly AppDbContext _db;
    private readonly ILogger<StockService> _logger;

    public StockService(AppDbContext db, ILogger<StockService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public static readonly Expression<Func<StockMovement, StockMovementDto>> ToDto = m => new StockMovementDto
    {
        Id = m.Id,
        ProductId = m.ProductId,
        ProductName = m.Product!.Name,
        ProductSku = m.Product!.Sku,
        Type = m.Type,
        Quantity = m.Quantity,
        PreviousQuantity = m.PreviousQuantity,
        NewQuantity = m.NewQuantity,
        Note = m.Note,
        CreatedAt = m.CreatedAt
    };

    public Task<StockChangeResultDto> StockInAsync(int productId, StockChangeRequest request)
    {
        return ApplyStockChangeAsync(productId, StockMovementType.StockIn, request.Quantity!.Value, request.Note);
    }

    public Task<StockChangeResultDto> StockOutAsync(int productId, StockChangeRequest request)
    {
        return ApplyStockChangeAsync(productId, StockMovementType.StockOut, request.Quantity!.Value, request.Note);
    }

    /// <summary>
    /// Reads the product, checks the rule, writes product + movement in one transaction.
    ///
    /// How concurrency is handled (PostgreSQL):
    ///   Request A and request B both read StockQuantity = 5 (xmin = 100) and both want to remove 4.
    ///   A saves first: UPDATE ... SET StockQuantity = 1 WHERE Id = 7 AND xmin = 100  -> 1 row, xmin becomes 101.
    ///   B saves:       UPDATE ... SET StockQuantity = 1 WHERE Id = 7 AND xmin = 100  -> 0 rows (xmin is now 101).
    ///   EF Core sees "0 rows affected" and throws DbUpdateConcurrencyException; B's movement is rolled back.
    ///   B then starts again, reads the NEW quantity (1), and correctly fails with "Insufficient stock".
    /// </summary>
    private async Task<StockChangeResultDto> ApplyStockChangeAsync(
        int productId, StockMovementType type, int quantity, string? note)
    {
        // Defensive check for callers that bypass the DTO validation (e.g. unit tests, the seeder).
        if (quantity <= 0)
        {
            throw new AppException("Quantity must be greater than zero.");
        }

        for (int attempt = 1; ; attempt++)
        {
            // Tracked read: EF Core remembers the original Version (xmin) for the concurrency check.
            Product product = await _db.Products.FirstOrDefaultAsync(p => p.Id == productId)
                              ?? throw AppException.NotFound($"Product {productId} was not found.");

            int previousQuantity = product.StockQuantity;

            // long arithmetic so a huge stock-in cannot overflow int and wrap around to a negative number.
            long newQuantity = type == StockMovementType.StockIn
                ? (long)previousQuantity + quantity
                : (long)previousQuantity - quantity;

            if (newQuantity < 0)
            {
                // 409 Conflict: the request is well-formed, but it conflicts with the current state.
                throw AppException.Conflict(
                    $"Insufficient stock for '{product.Name}': requested {quantity}, but only {previousQuantity} available.");
            }

            if (newQuantity > int.MaxValue)
            {
                throw AppException.Conflict("This stock-in would exceed the maximum quantity that can be stored.");
            }

            DateTime now = DateTime.UtcNow;
            product.StockQuantity = (int)newQuantity;
            product.UpdatedAt = now;

            var movement = new StockMovement
            {
                ProductId = product.Id,
                Type = type,
                Quantity = quantity,
                PreviousQuantity = previousQuantity,
                NewQuantity = (int)newQuantity,
                Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                CreatedAt = now
            };
            _db.StockMovements.Add(movement);

            try
            {
                // One call = one transaction: UPDATE "Products" ... WHERE xmin = ...; INSERT INTO "StockMovements" ...
                await _db.SaveChangesAsync();

                var movementDto = new StockMovementDto
                {
                    Id = movement.Id,
                    ProductId = product.Id,
                    ProductName = product.Name,
                    ProductSku = product.Sku,
                    Type = movement.Type,
                    Quantity = movement.Quantity,
                    PreviousQuantity = movement.PreviousQuantity,
                    NewQuantity = movement.NewQuantity,
                    Note = movement.Note,
                    CreatedAt = movement.CreatedAt
                };

                ProductDto productDto = await _db.Products
                    .AsNoTracking()
                    .Where(p => p.Id == productId)
                    .Select(ProductService.ToDto)
                    .FirstAsync();

                return new StockChangeResultDto { Movement = movementDto, Product = productDto };
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
            {
                // Another request changed this product between our read and our write.
                // Nothing was saved (the transaction was rolled back). Forget our stale copies
                // and go round the loop again with fresh data.
                _logger.LogInformation(
                    "Concurrency conflict on product {ProductId} (attempt {Attempt} of {MaxAttempts}); retrying.",
                    productId, attempt, MaxAttempts);
                _db.ChangeTracker.Clear();
            }
            // On the last attempt the exception is not caught here; ExceptionHandlingMiddleware returns 409.
        }
    }

    /// <summary>A product's stock history, newest first, one page at a time.</summary>
    public async Task<PagedResult<StockMovementDto>> GetMovementsAsync(int productId, StockMovementQueryParameters parameters)
    {
        bool productExists = await _db.Products.AnyAsync(p => p.Id == productId);
        if (!productExists)
        {
            throw AppException.NotFound($"Product {productId} was not found.");
        }

        IQueryable<StockMovement> query = _db.StockMovements
            .AsNoTracking()
            .Where(m => m.ProductId == productId);

        int totalCount = await query.CountAsync();

        List<StockMovementDto> items = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id) // movements in the same millisecond still have a fixed order
            .Skip((parameters.Page - 1) * parameters.PageSize)
            .Take(parameters.PageSize)
            .Select(ToDto)
            .ToListAsync();

        return PagedResult<StockMovementDto>.Create(items, parameters.Page, parameters.PageSize, totalCount);
    }
}
