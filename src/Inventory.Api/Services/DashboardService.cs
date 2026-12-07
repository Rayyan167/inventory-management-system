using Inventory.Api.Data;
using Inventory.Api.DTOs;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Services;

/// <summary>
/// Builds the dashboard summary. Every number is calculated by the database (COUNT / SUM),
/// so no product rows are loaded into memory just to count them.
/// </summary>
public class DashboardService
{
    private readonly AppDbContext _db;

    public DashboardService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardDto> GetDashboardAsync()
    {
        // Note: one DbContext cannot run two queries at the same time, so these run one after another.
        int totalProducts = await _db.Products.CountAsync();
        int totalCategories = await _db.Categories.CountAsync();

        // Cast to long BEFORE summing so the SQL SUM cannot overflow an int.
        long totalUnits = await _db.Products.SumAsync(p => (long)p.StockQuantity);
        decimal totalValue = await _db.Products.SumAsync(p => p.StockQuantity * p.UnitPrice);

        int lowStockCount = await _db.Products.CountAsync(p => p.StockQuantity <= p.MinimumStockThreshold);
        int outOfStockCount = await _db.Products.CountAsync(p => p.StockQuantity == 0);

        List<ProductDto> lowStockProducts = await _db.Products
            .AsNoTracking()
            .Where(p => p.StockQuantity <= p.MinimumStockThreshold)
            .OrderBy(p => p.StockQuantity)
            .ThenBy(p => p.Name)
            .Take(5)
            .Select(ProductService.ToDto)
            .ToListAsync();

        List<StockMovementDto> recentMovements = await _db.StockMovements
            .AsNoTracking()
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(10)
            .Select(StockService.ToDto)
            .ToListAsync();

        return new DashboardDto
        {
            TotalProducts = totalProducts,
            TotalCategories = totalCategories,
            TotalInventoryUnits = totalUnits,
            TotalInventoryValue = totalValue,
            LowStockCount = lowStockCount,
            OutOfStockCount = outOfStockCount,
            LowStockProducts = lowStockProducts,
            RecentMovements = recentMovements
        };
    }
}
