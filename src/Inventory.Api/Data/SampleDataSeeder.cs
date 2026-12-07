using Inventory.Api.DTOs;
using Inventory.Api.Models;
using Inventory.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Data;

/// <summary>
/// Fills an EMPTY database with a few categories, products and stock movements so the app
/// has something to show on first run. Only runs when the setting "SeedSampleData" is true
/// (it is in appsettings.Development.json) and the database has no categories yet.
///
/// It uses the real services (not raw inserts), so the sample data follows exactly the same
/// rules as data entered through the API: opening stock and every change create movements.
/// </summary>
public static class SampleDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        // Services like AppDbContext are "scoped", so we need our own scope outside an HTTP request.
        using IServiceScope scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<AppDbContext>>();

        try
        {
            if (await db.Categories.AnyAsync())
            {
                return; // already has data - never seed twice
            }

            var productService = scope.ServiceProvider.GetRequiredService<ProductService>();
            var stockService = scope.ServiceProvider.GetRequiredService<StockService>();

            var electronics = new Category { Name = "Electronics", Description = "Computer accessories and gadgets" };
            var office = new Category { Name = "Office Supplies", Description = "Paper, pens and desk items" };
            var furniture = new Category { Name = "Furniture", Description = "Desks, chairs and storage" };
            db.Categories.AddRange(electronics, office, furniture);
            await db.SaveChangesAsync();

            ProductDto keyboard = await productService.CreateAsync(NewProduct("Wireless Keyboard", "KB-100", 49.99m, 25, 10, electronics.Id));
            ProductDto mouse = await productService.CreateAsync(NewProduct("Optical Mouse", "MS-200", 19.50m, 8, 10, electronics.Id));
            await productService.CreateAsync(NewProduct("27\" Monitor", "MN-270", 229.00m, 12, 3, electronics.Id));
            ProductDto paper = await productService.CreateAsync(NewProduct("A4 Copy Paper (500 sheets)", "PP-A4", 6.25m, 120, 40, office.Id));
            await productService.CreateAsync(NewProduct("Blue Ballpoint Pens (10 pack)", "PN-BL10", 3.80m, 0, 15, office.Id));
            await productService.CreateAsync(NewProduct("Ergonomic Office Chair", "CH-ERG", 189.00m, 4, 5, furniture.Id));

            await stockService.StockOutAsync(keyboard.Id, new StockChangeRequest { Quantity = 6, Note = "Order #1001" });
            await stockService.StockInAsync(mouse.Id, new StockChangeRequest { Quantity = 5, Note = "Supplier delivery" });
            await stockService.StockOutAsync(mouse.Id, new StockChangeRequest { Quantity = 7, Note = "Order #1002" });
            await stockService.StockOutAsync(paper.Id, new StockChangeRequest { Quantity = 30, Note = "Internal use" });

            logger.LogInformation("Sample data created.");
        }
        catch (Exception ex)
        {
            // Most likely the database or its tables do not exist yet. Do not crash the app; explain instead.
            logger.LogError(ex, "Could not seed sample data. Did you run 'dotnet ef database update'? See README.md.");
        }
    }

    private static CreateProductRequest NewProduct(
        string name, string sku, decimal price, int stock, int threshold, int categoryId)
    {
        return new CreateProductRequest
        {
            Name = name,
            Sku = sku,
            UnitPrice = price,
            StockQuantity = stock,
            MinimumStockThreshold = threshold,
            CategoryId = categoryId
        };
    }
}
