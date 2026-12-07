using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inventory.Api.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Tests;

/// <summary>Helpers shared by the integration tests so each test can focus on what it checks.</summary>
public static class TestHelpers
{
    // Same JSON settings as the API: camelCase names and enums as strings.
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>A SKU that no other test uses (all test classes share one API instance per class).</summary>
    public static string UniqueSku(string prefix = "SKU")
    {
        return $"{prefix}-{Guid.NewGuid().ToString("N")[..8]}".ToUpperInvariant();
    }

    public static async Task<T> ReadAsAsync<T>(HttpResponseMessage response)
    {
        T? value = await response.Content.ReadFromJsonAsync<T>(JsonOptions);
        Assert.NotNull(value);
        return value;
    }

    public static Task<ProblemDetails> ReadProblemAsync(HttpResponseMessage response)
    {
        return ReadAsAsync<ProblemDetails>(response);
    }

    public static async Task<CategoryDto> CreateCategoryAsync(HttpClient client, string? name = null)
    {
        var request = new CategoryRequest { Name = name ?? "Category " + Guid.NewGuid().ToString("N")[..8] };
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/categories", request, JsonOptions);
        response.EnsureSuccessStatusCode();
        return await ReadAsAsync<CategoryDto>(response);
    }

    public static CreateProductRequest ValidProductRequest(
        int categoryId,
        string? name = null,
        string? sku = null,
        decimal unitPrice = 10.00m,
        int stockQuantity = 0,
        int minimumStockThreshold = 5)
    {
        return new CreateProductRequest
        {
            Name = name ?? "Test Product",
            Sku = sku ?? UniqueSku(),
            Description = "Created by a test",
            UnitPrice = unitPrice,
            StockQuantity = stockQuantity,
            MinimumStockThreshold = minimumStockThreshold,
            CategoryId = categoryId
        };
    }

    public static async Task<ProductDto> CreateProductAsync(HttpClient client, CreateProductRequest request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/products", request, JsonOptions);
        response.EnsureSuccessStatusCode();
        return await ReadAsAsync<ProductDto>(response);
    }

    /// <summary>Creates a new category and a product in it with the given stock.</summary>
    public static async Task<ProductDto> CreateProductWithStockAsync(HttpClient client, int stock, int threshold = 5)
    {
        CategoryDto category = await CreateCategoryAsync(client);
        return await CreateProductAsync(client,
            ValidProductRequest(category.Id, stockQuantity: stock, minimumStockThreshold: threshold));
    }

    public static Task<HttpResponseMessage> StockInAsync(HttpClient client, int productId, int quantity, string? note = null)
    {
        return client.PostAsJsonAsync($"/api/products/{productId}/stock-in",
            new StockChangeRequest { Quantity = quantity, Note = note }, JsonOptions);
    }

    public static Task<HttpResponseMessage> StockOutAsync(HttpClient client, int productId, int quantity, string? note = null)
    {
        return client.PostAsJsonAsync($"/api/products/{productId}/stock-out",
            new StockChangeRequest { Quantity = quantity, Note = note }, JsonOptions);
    }

    public static async Task<ProductDto> GetProductAsync(HttpClient client, int productId)
    {
        HttpResponseMessage response = await client.GetAsync($"/api/products/{productId}");
        response.EnsureSuccessStatusCode();
        return await ReadAsAsync<ProductDto>(response);
    }

    public static async Task<PagedResult<StockMovementDto>> GetMovementsAsync(HttpClient client, int productId, string query = "")
    {
        HttpResponseMessage response = await client.GetAsync($"/api/products/{productId}/stock-movements{query}");
        response.EnsureSuccessStatusCode();
        return await ReadAsAsync<PagedResult<StockMovementDto>>(response);
    }
}
