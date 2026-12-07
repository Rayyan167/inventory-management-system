using System.Net;
using System.Net.Http.Json;
using Inventory.Api.DTOs;
using Inventory.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Tests;

/// <summary>
/// Integration tests for the most important part of the system:
/// POST /api/products/{id}/stock-in, /stock-out and GET /stock-movements.
/// </summary>
public class StockTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public StockTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task StockIn_IncreasesQuantity_AndReturnsMovementAndUpdatedProduct()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10);

        HttpResponseMessage response = await TestHelpers.StockInAsync(_client, product.Id, 15, "Supplier delivery");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        StockChangeResultDto result = await TestHelpers.ReadAsAsync<StockChangeResultDto>(response);
        Assert.Equal(StockMovementType.StockIn, result.Movement.Type);
        Assert.Equal(15, result.Movement.Quantity);
        Assert.Equal(10, result.Movement.PreviousQuantity);
        Assert.Equal(25, result.Movement.NewQuantity);
        Assert.Equal("Supplier delivery", result.Movement.Note);
        Assert.Equal(25, result.Product.StockQuantity);
        Assert.Equal(25, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
    }

    [Fact]
    public async Task StockOut_DecreasesQuantity()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10);

        HttpResponseMessage response = await TestHelpers.StockOutAsync(_client, product.Id, 4, "Order #1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        StockChangeResultDto result = await TestHelpers.ReadAsAsync<StockChangeResultDto>(response);
        Assert.Equal(StockMovementType.StockOut, result.Movement.Type);
        Assert.Equal(10, result.Movement.PreviousQuantity);
        Assert.Equal(6, result.Movement.NewQuantity);
        Assert.Equal(6, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
    }

    [Fact]
    public async Task StockOut_OfExactlyAllStock_LeavesZero()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 7);

        HttpResponseMessage response = await TestHelpers.StockOutAsync(_client, product.Id, 7);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
    }

    [Fact]
    public async Task StockOut_MoreThanAvailable_Returns409_AndChangesNothing()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 5);

        HttpResponseMessage response = await TestHelpers.StockOutAsync(_client, product.Id, 6);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        ProblemDetails problem = await TestHelpers.ReadProblemAsync(response);
        Assert.Contains("Insufficient stock", problem.Detail);
        Assert.Contains("only 5 available", problem.Detail);

        // Nothing changed: stock is still 5 and only the opening movement exists.
        Assert.Equal(5, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
        Assert.Single((await TestHelpers.GetMovementsAsync(_client, product.Id)).Items);
    }

    [Fact]
    public async Task StockOut_FromEmptyProduct_Returns409()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 0);

        HttpResponseMessage response = await TestHelpers.StockOutAsync(_client, product.Id, 1);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(0, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
    }

    [Theory]
    [InlineData("stock-in", 0)]
    [InlineData("stock-in", -5)]
    [InlineData("stock-out", 0)]
    [InlineData("stock-out", -1)]
    public async Task StockChange_WithZeroOrNegativeQuantity_Returns400(string endpoint, int quantity)
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10);

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/api/products/{product.Id}/{endpoint}", new StockChangeRequest { Quantity = quantity });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails problem = await TestHelpers.ReadAsAsync<ValidationProblemDetails>(response);
        Assert.Contains("Quantity", problem.Errors.Keys);
        Assert.Equal(10, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
    }

    [Fact]
    public async Task StockChange_WithMissingQuantity_Returns400()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10);

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/api/products/{product.Id}/stock-in", new { note = "no quantity" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task StockChange_WithTooLongNote_Returns400()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10);

        HttpResponseMessage response = await TestHelpers.StockInAsync(_client, product.Id, 1, new string('x', 501));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("stock-in")]
    [InlineData("stock-out")]
    public async Task StockChange_OnUnknownProduct_Returns404(string endpoint)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(
            $"/api/products/999999/{endpoint}", new StockChangeRequest { Quantity = 1 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task History_RecordsCorrectPreviousAndNewQuantities_NewestFirst()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10); // 0 -> 10
        await TestHelpers.StockInAsync(_client, product.Id, 5);                                  // 10 -> 15
        await TestHelpers.StockOutAsync(_client, product.Id, 3);                                 // 15 -> 12
        await TestHelpers.StockOutAsync(_client, product.Id, 100);                               // rejected
        await TestHelpers.StockOutAsync(_client, product.Id, 12);                                // 12 -> 0

        PagedResult<StockMovementDto> history = await TestHelpers.GetMovementsAsync(_client, product.Id);

        Assert.Equal(4, history.TotalCount); // the rejected stock-out left no trace
        var steps = history.Items
            .Select(m => (m.Type, m.Quantity, m.PreviousQuantity, m.NewQuantity))
            .ToList();
        Assert.Equal(new[]
        {
            (StockMovementType.StockOut, 12, 12, 0),
            (StockMovementType.StockOut, 3, 15, 12),
            (StockMovementType.StockIn, 5, 10, 15),
            (StockMovementType.StockIn, 10, 0, 10)
        }, steps);

        // Each movement starts where the previous one ended, and the last one matches the product.
        Assert.Equal(0, (await TestHelpers.GetProductAsync(_client, product.Id)).StockQuantity);
    }

    [Fact]
    public async Task History_IsPaginated()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 1);
        for (int i = 0; i < 4; i++)
        {
            await TestHelpers.StockInAsync(_client, product.Id, 1);
        }

        PagedResult<StockMovementDto> page2 = await TestHelpers.GetMovementsAsync(_client, product.Id, "?page=2&pageSize=2");

        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
        Assert.Equal(2, page2.Items.Count);
        Assert.True(page2.HasPreviousPage);
        Assert.True(page2.HasNextPage);
    }

    [Fact]
    public async Task History_OfUnknownProduct_Returns404()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/products/999999/stock-movements");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task StockOut_ThatCrossesThreshold_MakesProductLowStock()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10, threshold: 5);
        Assert.False(product.IsLowStock);

        HttpResponseMessage response = await TestHelpers.StockOutAsync(_client, product.Id, 5); // 10 -> 5 (= threshold)

        StockChangeResultDto result = await TestHelpers.ReadAsAsync<StockChangeResultDto>(response);
        Assert.True(result.Product.IsLowStock);
    }
}
