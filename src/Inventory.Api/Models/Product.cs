namespace Inventory.Api.Models;

/// <summary>
/// Something we keep in stock. StockQuantity is the current number of units on hand.
///
/// IMPORTANT: StockQuantity is only ever changed by StockService (stock-in / stock-out),
/// which always records a StockMovement at the same time. The normal "edit product" endpoint
/// (PUT) does not touch it, so the movement history always explains the current quantity.
/// </summary>
public class Product
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Stock Keeping Unit: a unique product code, stored in upper case (e.g. "KB-100").</summary>
    public string Sku { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Stored as numeric(18,2) in PostgreSQL: exact money values, no floating-point rounding errors.</summary>
    public decimal UnitPrice { get; set; }

    public int StockQuantity { get; set; }

    /// <summary>When StockQuantity is less than or equal to this number the product counts as "low stock".</summary>
    public int MinimumStockThreshold { get; set; }

    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// Concurrency token. In PostgreSQL this property is mapped to the hidden system column "xmin",
    /// which PostgreSQL changes automatically every time the row is updated.
    /// EF Core adds "WHERE xmin = @originalValue" to every UPDATE of a product, so if another request
    /// changed the row after we read it, our UPDATE affects 0 rows and EF Core throws
    /// DbUpdateConcurrencyException instead of silently overwriting the other change.
    /// It is not a real column we create; see AppDbContext.
    /// </summary>
    public uint Version { get; set; }

    public List<StockMovement> StockMovements { get; set; } = new();
}
