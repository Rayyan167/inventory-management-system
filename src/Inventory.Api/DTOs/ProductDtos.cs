using System.ComponentModel.DataAnnotations;

namespace Inventory.Api.DTOs;

/// <summary>
/// Fields shared by "create product" and "edit product".
/// Nullable + [Required] means "the client MUST send this value": without the "?",
/// a missing price would silently become 0.
/// </summary>
public abstract class ProductRequestBase : IValidatableObject
{
    [Required]
    [StringLength(150)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Letters, digits, "-" and "_" only. Stored in upper case, so "kb-100" and "KB-100" are the same SKU.</summary>
    [Required]
    [StringLength(50)]
    [RegularExpression("^[A-Za-z0-9_-]+$", ErrorMessage = "SKU may only contain letters, digits, '-' and '_'.")]
    public string Sku { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }

    [Required]
    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "Unit price must be between 0 and 1,000,000,000.")]
    public decimal? UnitPrice { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "Minimum stock threshold must be between 0 and 1,000,000.")]
    public int MinimumStockThreshold { get; set; }

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Please choose a category.")]
    public int? CategoryId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // The database column is numeric(18,2). Rejecting 9.999 is clearer than silently rounding it.
        if (UnitPrice.HasValue && decimal.Round(UnitPrice.Value, 2) != UnitPrice.Value)
        {
            yield return new ValidationResult(
                "Unit price can have at most 2 decimal places.", new[] { nameof(UnitPrice) });
        }
    }
}

/// <summary>Body of POST /api/products. The only place where a starting stock quantity can be given.</summary>
public class CreateProductRequest : ProductRequestBase
{
    /// <summary>Opening stock. If greater than 0, an opening "StockIn" movement is recorded.</summary>
    [Range(0, 1_000_000, ErrorMessage = "Stock quantity must be between 0 and 1,000,000.")]
    public int StockQuantity { get; set; }
}

/// <summary>
/// Body of PUT /api/products/{id}. Deliberately has NO StockQuantity property:
/// stock can only change through stock-in / stock-out, which record a movement.
/// If a client sends "stockQuantity" anyway, the JSON deserializer simply ignores it.
/// </summary>
public class UpdateProductRequest : ProductRequestBase
{
}

/// <summary>What the API returns for a product (list, details, create, update).</summary>
public class ProductDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal UnitPrice { get; set; }
    public int StockQuantity { get; set; }
    public int MinimumStockThreshold { get; set; }

    /// <summary>True when StockQuantity &lt;= MinimumStockThreshold.</summary>
    public bool IsLowStock { get; set; }

    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;

    /// <summary>Number of stock movements. A product with movements cannot be deleted (its history is kept).</summary>
    public int MovementCount { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Query string of GET /api/products, e.g.
/// ?search=keyboard&amp;categoryId=2&amp;lowStockOnly=true&amp;sortBy=price&amp;sortDirection=desc&amp;page=1&amp;pageSize=10
/// </summary>
public class ProductQueryParameters
{
    public const int MaxPageSize = 100;

    /// <summary>Matches part of the product name or SKU (case-insensitive).</summary>
    [StringLength(100)]
    public string? Search { get; set; }

    /// <summary>Only products in this category.</summary>
    public int? CategoryId { get; set; }

    /// <summary>Only products whose stock is at or below their minimum threshold.</summary>
    public bool LowStockOnly { get; set; }

    /// <summary>name, price, stock or createdAt (default: name).</summary>
    [RegularExpression("(?i)^(name|price|stock|createdAt)$",
        ErrorMessage = "sortBy must be one of: name, price, stock, createdAt.")]
    public string SortBy { get; set; } = "name";

    /// <summary>asc or desc (default: asc).</summary>
    [RegularExpression("(?i)^(asc|desc)$", ErrorMessage = "sortDirection must be 'asc' or 'desc'.")]
    public string SortDirection { get; set; } = "asc";

    [Range(1, 100_000, ErrorMessage = "page must be between 1 and 100,000.")]
    public int Page { get; set; } = 1;

    /// <summary>Items per page, 1 to 100 (default 10).</summary>
    [Range(1, MaxPageSize, ErrorMessage = "pageSize must be between 1 and 100.")]
    public int PageSize { get; set; } = 10;
}
