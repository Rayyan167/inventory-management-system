using System.Net;
using System.Net.Http.Json;
using Inventory.Api.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Tests;

/// <summary>
/// GET /api/products (search, filter, sort, paging), GET /api/products/low-stock and GET /api/dashboard.
/// Every test creates its own products with a unique word in the name or its own category,
/// so tests in this class do not see each other's data.
/// </summary>
public class ProductListingTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ProductListingTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private async Task<PagedResult<ProductDto>> GetPageAsync(string query)
    {
        HttpResponseMessage response = await _client.GetAsync("/api/products" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await TestHelpers.ReadAsAsync<PagedResult<ProductDto>>(response);
    }

    [Fact]
    public async Task Search_MatchesNameOrSku_CaseInsensitive()
    {
        string word = "Zebra" + Guid.NewGuid().ToString("N")[..6];
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, name: $"{word} Lamp"));
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, name: "Other", sku: word + "-SKU"));
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, name: "Not matching"));

        PagedResult<ProductDto> result = await GetPageAsync($"?search={word.ToLowerInvariant()}");

        Assert.Equal(2, result.TotalCount);
    }

    [Fact]
    public async Task Filter_ByCategory_ReturnsOnlyThatCategory()
    {
        CategoryDto wanted = await TestHelpers.CreateCategoryAsync(_client);
        CategoryDto other = await TestHelpers.CreateCategoryAsync(_client);
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(wanted.Id));
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(wanted.Id));
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(other.Id));

        PagedResult<ProductDto> result = await GetPageAsync($"?categoryId={wanted.Id}");

        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Items, p => Assert.Equal(wanted.Id, p.CategoryId));
    }

    [Fact]
    public async Task Filter_LowStockOnly_UsesLessThanOrEqualToThreshold()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        ProductDto below = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: 2, minimumStockThreshold: 5));
        ProductDto equal = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: 5, minimumStockThreshold: 5));
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: 6, minimumStockThreshold: 5));

        PagedResult<ProductDto> result = await GetPageAsync($"?categoryId={category.Id}&lowStockOnly=true");

        Assert.Equal(new[] { below.Id, equal.Id }.OrderBy(id => id), result.Items.Select(p => p.Id).OrderBy(id => id));
    }

    [Fact]
    public async Task Sort_ByPriceDescending()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        foreach (decimal price in new[] { 5m, 50m, 20m })
        {
            await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, unitPrice: price));
        }

        PagedResult<ProductDto> result = await GetPageAsync($"?categoryId={category.Id}&sortBy=price&sortDirection=desc");

        Assert.Equal(new[] { 50m, 20m, 5m }, result.Items.Select(p => p.UnitPrice));
    }

    [Fact]
    public async Task Sort_ByStockAscending()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        foreach (int stock in new[] { 30, 10, 20 })
        {
            await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: stock));
        }

        PagedResult<ProductDto> result = await GetPageAsync($"?categoryId={category.Id}&sortBy=stock&sortDirection=asc");

        Assert.Equal(new[] { 10, 20, 30 }, result.Items.Select(p => p.StockQuantity));
    }

    [Fact]
    public async Task Pagination_ReturnsCorrectPageAndMetadata()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        string[] names = { "Item A", "Item B", "Item C", "Item D", "Item E" };
        foreach (string name in names)
        {
            await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, name: name));
        }

        PagedResult<ProductDto> page2 = await GetPageAsync($"?categoryId={category.Id}&sortBy=name&page=2&pageSize=2");
        PagedResult<ProductDto> page3 = await GetPageAsync($"?categoryId={category.Id}&sortBy=name&page=3&pageSize=2");

        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
        Assert.Equal(new[] { "Item C", "Item D" }, page2.Items.Select(p => p.Name));
        Assert.Equal(new[] { "Item E" }, page3.Items.Select(p => p.Name));
        Assert.False(page3.HasNextPage);
    }

    [Fact]
    public async Task Pagination_PageBeyondTheEnd_ReturnsEmptyItems()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id));

        PagedResult<ProductDto> result = await GetPageAsync($"?categoryId={category.Id}&page=5");

        Assert.Empty(result.Items);
        Assert.Equal(1, result.TotalCount);
    }

    [Theory]
    [InlineData("?pageSize=0", "PageSize")]
    [InlineData("?pageSize=101", "PageSize")]
    [InlineData("?page=0", "Page")]
    [InlineData("?sortBy=password", "SortBy")]
    [InlineData("?sortDirection=sideways", "SortDirection")]
    public async Task InvalidQueryParameters_Return400(string query, string expectedField)
    {
        HttpResponseMessage response = await _client.GetAsync("/api/products" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails problem = await TestHelpers.ReadAsAsync<ValidationProblemDetails>(response);
        Assert.Contains(expectedField, problem.Errors.Keys);
    }

    [Fact]
    public async Task LowStockEndpoint_IncludesProductsAtOrBelowThreshold_LowestFirst()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        ProductDto atThreshold = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: 3, minimumStockThreshold: 3));
        ProductDto empty = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: 0, minimumStockThreshold: 3));
        ProductDto healthy = await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id, stockQuantity: 4, minimumStockThreshold: 3));

        List<ProductDto> lowStock = (await _client.GetFromJsonAsync<List<ProductDto>>("/api/products/low-stock", TestHelpers.JsonOptions))!;
        List<int> ids = lowStock.Select(p => p.Id).ToList();

        Assert.Contains(atThreshold.Id, ids);
        Assert.Contains(empty.Id, ids);
        Assert.DoesNotContain(healthy.Id, ids);
        Assert.True(ids.IndexOf(empty.Id) < ids.IndexOf(atThreshold.Id));
        Assert.All(lowStock, p => Assert.True(p.IsLowStock));
    }

    [Fact]
    public async Task Dashboard_ReturnsCorrectTotals_OnAFreshDatabase()
    {
        // Own factory = own empty database, so the totals are exact.
        using var factory = new CustomWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        CategoryDto category = await TestHelpers.CreateCategoryAsync(client);
        await TestHelpers.CreateCategoryAsync(client);
        ProductDto a = await TestHelpers.CreateProductAsync(client, TestHelpers.ValidProductRequest(category.Id, unitPrice: 2.50m, stockQuantity: 10, minimumStockThreshold: 2));
        await TestHelpers.CreateProductAsync(client, TestHelpers.ValidProductRequest(category.Id, unitPrice: 100m, stockQuantity: 1, minimumStockThreshold: 5));
        await TestHelpers.CreateProductAsync(client, TestHelpers.ValidProductRequest(category.Id, unitPrice: 1m, stockQuantity: 0, minimumStockThreshold: 0));
        await TestHelpers.StockOutAsync(client, a.Id, 4); // a: 10 -> 6

        DashboardDto dashboard = (await client.GetFromJsonAsync<DashboardDto>("/api/dashboard", TestHelpers.JsonOptions))!;

        Assert.Equal(3, dashboard.TotalProducts);
        Assert.Equal(2, dashboard.TotalCategories);
        Assert.Equal(7, dashboard.TotalInventoryUnits);          // 6 + 1 + 0
        Assert.Equal(115m, dashboard.TotalInventoryValue);       // 6*2.50 + 1*100 + 0
        Assert.Equal(2, dashboard.LowStockCount);                // 1 <= 5 and 0 <= 0
        Assert.Equal(1, dashboard.OutOfStockCount);
        Assert.Equal(2, dashboard.LowStockProducts.Count);
        Assert.Equal(3, dashboard.RecentMovements.Count);        // 2 opening + 1 stock-out
        Assert.Equal(a.Id, dashboard.RecentMovements[0].ProductId); // newest first
    }
}
