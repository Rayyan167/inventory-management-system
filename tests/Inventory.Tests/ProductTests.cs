using System.Net;
using System.Net.Http.Json;
using Inventory.Api.DTOs;
using Inventory.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Tests;

/// <summary>Integration tests for product CRUD: POST/GET/PUT/DELETE /api/products.</summary>
public class ProductTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ProductTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    // ---------- Create ----------

    [Fact]
    public async Task Create_WithValidData_Returns201WithLocationAndNormalisedSku()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        CreateProductRequest request = TestHelpers.ValidProductRequest(category.Id, name: "  Wireless Keyboard  ",
            sku: "kb-" + Guid.NewGuid().ToString("N")[..6], unitPrice: 49.99m);

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/products", request, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);

        ProductDto created = await TestHelpers.ReadAsAsync<ProductDto>(response);
        Assert.True(created.Id > 0);
        Assert.Equal("Wireless Keyboard", created.Name);              // trimmed
        Assert.Equal(request.Sku.ToUpperInvariant(), created.Sku);    // stored in upper case
        Assert.Equal(49.99m, created.UnitPrice);
        Assert.Equal(category.Name, created.CategoryName);
    }

    [Fact]
    public async Task Create_WithOpeningStock_RecordsOpeningStockInMovement()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);

        ProductDto product = await TestHelpers.CreateProductAsync(_client,
            TestHelpers.ValidProductRequest(category.Id, stockQuantity: 25));

        Assert.Equal(25, product.StockQuantity);
        PagedResult<StockMovementDto> history = await TestHelpers.GetMovementsAsync(_client, product.Id);
        StockMovementDto opening = Assert.Single(history.Items);
        Assert.Equal(StockMovementType.StockIn, opening.Type);
        Assert.Equal(25, opening.Quantity);
        Assert.Equal(0, opening.PreviousQuantity);
        Assert.Equal(25, opening.NewQuantity);
        Assert.Equal("Opening stock", opening.Note);
    }

    [Fact]
    public async Task Create_WithZeroStock_RecordsNoMovement()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 0);

        PagedResult<StockMovementDto> history = await TestHelpers.GetMovementsAsync(_client, product.Id);
        Assert.Empty(history.Items);
        Assert.Equal(0, product.MovementCount);
    }

    [Fact]
    public async Task Create_WithMissingRequiredFields_Returns400WithFieldErrors()
    {
        // Name empty, SKU empty, no price, no category.
        var body = new { name = "", sku = "", stockQuantity = 0 };

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/products", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails problem = await TestHelpers.ReadAsAsync<ValidationProblemDetails>(response);
        Assert.Contains("Name", problem.Errors.Keys);
        Assert.Contains("Sku", problem.Errors.Keys);
        Assert.Contains("UnitPrice", problem.Errors.Keys);
        Assert.Contains("CategoryId", problem.Errors.Keys);
    }

    [Theory]
    [InlineData(-0.01, 0, 0, "UnitPrice")]
    [InlineData(10, -1, 0, "StockQuantity")]
    [InlineData(10, 0, -1, "MinimumStockThreshold")]
    [InlineData(9.999, 0, 0, "UnitPrice")] // more than 2 decimal places
    public async Task Create_WithInvalidNumbers_Returns400(double price, int stock, int threshold, string expectedField)
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        CreateProductRequest request = TestHelpers.ValidProductRequest(category.Id,
            unitPrice: (decimal)price, stockQuantity: stock, minimumStockThreshold: threshold);

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/products", request, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails problem = await TestHelpers.ReadAsAsync<ValidationProblemDetails>(response);
        Assert.Contains(expectedField, problem.Errors.Keys);
    }

    [Fact]
    public async Task Create_WithInvalidSkuCharacters_Returns400()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        CreateProductRequest request = TestHelpers.ValidProductRequest(category.Id, sku: "BAD SKU!");

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/products", request, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithUnknownCategory_Returns400()
    {
        CreateProductRequest request = TestHelpers.ValidProductRequest(categoryId: 999_999);

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/products", request, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ProblemDetails problem = await TestHelpers.ReadProblemAsync(response);
        Assert.Contains("does not exist", problem.Detail);
    }

    [Fact]
    public async Task Create_WithDuplicateSku_DifferentCase_Returns409()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        string sku = TestHelpers.UniqueSku("DUP");
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, sku: sku));

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/products",
            TestHelpers.ValidProductRequest(category.Id, sku: sku.ToLowerInvariant()), TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        ProblemDetails problem = await TestHelpers.ReadProblemAsync(response);
        Assert.Equal(409, problem.Status);
        Assert.Contains(sku, problem.Detail);
    }

    // ---------- Get ----------

    [Fact]
    public async Task GetById_ExistingProduct_Returns200WithLowStockFlag()
    {
        ProductDto created = await TestHelpers.CreateProductWithStockAsync(_client, stock: 3, threshold: 5);

        ProductDto fetched = await TestHelpers.GetProductAsync(_client, created.Id);

        Assert.Equal(created.Sku, fetched.Sku);
        Assert.Equal(3, fetched.StockQuantity);
        Assert.True(fetched.IsLowStock);
        Assert.Equal(1, fetched.MovementCount);
    }

    [Fact]
    public async Task GetById_UnknownProduct_Returns404ProblemDetails()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/products/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        ProblemDetails problem = await TestHelpers.ReadProblemAsync(response);
        Assert.Equal("Product 999999 was not found.", problem.Detail);
    }

    // ---------- Update ----------

    [Fact]
    public async Task Update_ChangesDetails_ButNeverTheStockQuantity()
    {
        ProductDto created = await TestHelpers.CreateProductWithStockAsync(_client, stock: 10);
        CategoryDto otherCategory = await TestHelpers.CreateCategoryAsync(_client);

        // A client tries to sneak in "stockQuantity": 999. UpdateProductRequest has no such property.
        var body = new
        {
            name = "Renamed Product",
            sku = created.Sku,
            unitPrice = 12.50m,
            minimumStockThreshold = 2,
            categoryId = otherCategory.Id,
            stockQuantity = 999
        };

        HttpResponseMessage response = await _client.PutAsJsonAsync($"/api/products/{created.Id}", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ProductDto updated = await TestHelpers.ReadAsAsync<ProductDto>(response);
        Assert.Equal("Renamed Product", updated.Name);
        Assert.Equal(12.50m, updated.UnitPrice);
        Assert.Equal(otherCategory.Id, updated.CategoryId);
        Assert.Equal(10, updated.StockQuantity); // unchanged
        Assert.Equal(1, updated.MovementCount);  // no movement was invented either
    }

    [Fact]
    public async Task Update_ToAnotherProductsSku_Returns409()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        ProductDto first = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id));
        ProductDto second = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id));

        var body = new UpdateProductRequest
        {
            Name = second.Name, Sku = first.Sku, UnitPrice = 1m, CategoryId = category.Id
        };
        HttpResponseMessage response = await _client.PutAsJsonAsync($"/api/products/{second.Id}", body, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_KeepingItsOwnSku_Succeeds()
    {
        ProductDto created = await TestHelpers.CreateProductWithStockAsync(_client, stock: 0);

        var body = new UpdateProductRequest
        {
            Name = "Same SKU", Sku = created.Sku, UnitPrice = 2m, CategoryId = created.CategoryId
        };
        HttpResponseMessage response = await _client.PutAsJsonAsync($"/api/products/{created.Id}", body, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Update_UnknownProduct_Returns404()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        var body = new UpdateProductRequest { Name = "X", Sku = TestHelpers.UniqueSku(), UnitPrice = 1m, CategoryId = category.Id };

        HttpResponseMessage response = await _client.PutAsJsonAsync("/api/products/999999", body, TestHelpers.JsonOptions);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Delete ----------

    [Fact]
    public async Task Delete_ProductWithoutHistory_Returns204ThenGetReturns404()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 0);

        HttpResponseMessage deleteResponse = await _client.DeleteAsync($"/api/products/{product.Id}");
        HttpResponseMessage getResponse = await _client.GetAsync($"/api/products/{product.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task Delete_ProductWithStockHistory_Returns409AndKeepsProduct()
    {
        ProductDto product = await TestHelpers.CreateProductWithStockAsync(_client, stock: 5);

        HttpResponseMessage response = await _client.DeleteAsync($"/api/products/{product.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        ProblemDetails problem = await TestHelpers.ReadProblemAsync(response);
        Assert.Contains("stock movement history", problem.Detail);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/products/{product.Id}")).StatusCode);
    }

    [Fact]
    public async Task Delete_UnknownProduct_Returns404()
    {
        HttpResponseMessage response = await _client.DeleteAsync("/api/products/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
