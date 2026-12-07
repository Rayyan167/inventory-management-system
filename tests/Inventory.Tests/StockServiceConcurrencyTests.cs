using Inventory.Api.Data;
using Inventory.Api.DTOs;
using Inventory.Api.Exceptions;
using Inventory.Api.Models;
using Inventory.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Inventory.Tests;

/// <summary>
/// Service-level unit tests for StockService's retry logic.
///
/// The in-memory provider has no xmin column, so it cannot produce a real concurrency conflict.
/// Instead, a SaveChanges interceptor simulates one: just before our SaveChanges runs, it lets a
/// "second request" (a separate DbContext) change the same product, and then throws
/// DbUpdateConcurrencyException - exactly what PostgreSQL + EF Core do when xmin no longer matches.
/// These tests prove the service then re-reads fresh data instead of using its stale copy.
/// </summary>
public class StockServiceConcurrencyTests
{
    private readonly InMemoryDatabaseRoot _databaseRoot = new();
    private readonly string _databaseName = "ConcurrencyTests_" + Guid.NewGuid();

    private AppDbContext CreateContext(params IInterceptor[] interceptors)
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(_databaseName, _databaseRoot)
            .AddInterceptors(interceptors)
            .Options;
        return new AppDbContext(options);
    }

    private static StockService CreateStockService(AppDbContext db)
    {
        return new StockService(db, NullLogger<StockService>.Instance);
    }

    /// <summary>Creates a category and a product with the given opening stock; returns the product id.</summary>
    private async Task<int> SeedProductAsync(int stock)
    {
        await using AppDbContext db = CreateContext();
        var category = new Category { Name = "Test" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();

        ProductDto product = await new ProductService(db).CreateAsync(new CreateProductRequest
        {
            Name = "Widget", Sku = "W-1", UnitPrice = 1m, StockQuantity = stock, CategoryId = category.Id
        });
        return product.Id;
    }

    /// <summary>"Another request" that removes stock through its own DbContext.</summary>
    private Func<Task> ConcurrentStockOut(int productId, int quantity)
    {
        return async () =>
        {
            await using AppDbContext otherDb = CreateContext();
            await CreateStockService(otherDb).StockOutAsync(productId, new StockChangeRequest { Quantity = quantity });
        };
    }

    [Fact]
    public async Task StockOut_AfterConflict_RetriesWithFreshQuantity_AndRecordsCorrectHistory()
    {
        int productId = await SeedProductAsync(stock: 10);
        var interceptor = new SimulatedConcurrencyConflictInterceptor(ConcurrentStockOut(productId, 3), conflictsToSimulate: 1);
        await using AppDbContext db = CreateContext(interceptor);

        // We read 10, but meanwhile another request takes 3 (10 -> 7). Our first save "loses the race".
        StockChangeResultDto result = await CreateStockService(db).StockOutAsync(productId, new StockChangeRequest { Quantity = 5 });

        Assert.Equal(1, interceptor.ConflictsThrown);
        Assert.Equal(7, result.Movement.PreviousQuantity); // not the stale 10
        Assert.Equal(2, result.Movement.NewQuantity);
        Assert.Equal(2, result.Product.StockQuantity);

        await using AppDbContext checkDb = CreateContext();
        Assert.Equal(3, await checkDb.StockMovements.CountAsync(m => m.ProductId == productId)); // opening + theirs + ours
    }

    [Fact]
    public async Task StockOut_AfterConflict_DoesNotOversell_WhenTheOtherRequestTookTheStock()
    {
        int productId = await SeedProductAsync(stock: 10);
        var interceptor = new SimulatedConcurrencyConflictInterceptor(ConcurrentStockOut(productId, 8), conflictsToSimulate: 1);
        await using AppDbContext db = CreateContext(interceptor);

        // We read 10 and want 5. Meanwhile another request takes 8 (10 -> 2). On retry only 2 are left.
        AppException exception = await Assert.ThrowsAsync<AppException>(() =>
            CreateStockService(db).StockOutAsync(productId, new StockChangeRequest { Quantity = 5 }));

        Assert.Equal(409, exception.StatusCode);
        Assert.Contains("only 2 available", exception.Message);

        await using AppDbContext checkDb = CreateContext();
        Product product = await checkDb.Products.SingleAsync(p => p.Id == productId);
        Assert.Equal(2, product.StockQuantity);
        Assert.Equal(2, await checkDb.StockMovements.CountAsync(m => m.ProductId == productId)); // opening + theirs only
    }

    [Fact]
    public async Task StockOut_WhenConflictsKeepHappening_GivesUpAfterMaxAttempts_AndSavesNothing()
    {
        int productId = await SeedProductAsync(stock: 10);
        var interceptor = new SimulatedConcurrencyConflictInterceptor(() => Task.CompletedTask, conflictsToSimulate: int.MaxValue);
        await using AppDbContext db = CreateContext(interceptor);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            CreateStockService(db).StockOutAsync(productId, new StockChangeRequest { Quantity = 1 }));

        Assert.Equal(StockService.MaxAttempts, interceptor.ConflictsThrown);
        await using AppDbContext checkDb = CreateContext();
        Assert.Equal(10, (await checkDb.Products.SingleAsync(p => p.Id == productId)).StockQuantity);
        Assert.Equal(1, await checkDb.StockMovements.CountAsync(m => m.ProductId == productId));
    }

    [Fact]
    public async Task StockIn_WithNonPositiveQuantity_IsRejectedEvenWithoutDtoValidation()
    {
        int productId = await SeedProductAsync(stock: 10);
        await using AppDbContext db = CreateContext();

        AppException exception = await Assert.ThrowsAsync<AppException>(() =>
            CreateStockService(db).StockInAsync(productId, new StockChangeRequest { Quantity = 0 }));

        Assert.Equal(400, exception.StatusCode);
    }

    /// <summary>
    /// Before a SaveChanges that inserts a stock movement: runs the "other request", then throws
    /// DbUpdateConcurrencyException, the same exception EF Core throws when "UPDATE ... WHERE xmin = @old"
    /// affects 0 rows. Nothing from our context is written.
    /// </summary>
    private sealed class SimulatedConcurrencyConflictInterceptor : SaveChangesInterceptor
    {
        private readonly Func<Task> _concurrentWrite;
        private readonly int _conflictsToSimulate;

        public SimulatedConcurrencyConflictInterceptor(Func<Task> concurrentWrite, int conflictsToSimulate)
        {
            _concurrentWrite = concurrentWrite;
            _conflictsToSimulate = conflictsToSimulate;
        }

        public int ConflictsThrown { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            bool isStockChange = eventData.Context!.ChangeTracker.Entries<StockMovement>()
                .Any(entry => entry.State == EntityState.Added);

            if (isStockChange && ConflictsThrown < _conflictsToSimulate)
            {
                ConflictsThrown++;
                await _concurrentWrite();
                throw new DbUpdateConcurrencyException("Simulated: another request updated this product first.");
            }

            return result;
        }
    }
}
