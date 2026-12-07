namespace Inventory.Api.DTOs;

/// <summary>Everything the dashboard page shows, returned by one request (GET /api/dashboard).</summary>
public class DashboardDto
{
    public int TotalProducts { get; set; }
    public int TotalCategories { get; set; }

    /// <summary>Sum of StockQuantity over all products. long, because a sum of many ints can exceed int.MaxValue.</summary>
    public long TotalInventoryUnits { get; set; }

    /// <summary>Sum of StockQuantity * UnitPrice over all products.</summary>
    public decimal TotalInventoryValue { get; set; }

    public int LowStockCount { get; set; }
    public int OutOfStockCount { get; set; }

    /// <summary>Up to 5 low-stock products, lowest stock first.</summary>
    public List<ProductDto> LowStockProducts { get; set; } = new();

    /// <summary>The 10 most recent stock movements across all products.</summary>
    public List<StockMovementDto> RecentMovements { get; set; } = new();
}
