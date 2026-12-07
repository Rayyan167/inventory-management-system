using System.Net;
using System.Net.Http.Json;
using Inventory.Api.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Tests;

/// <summary>Integration tests for /api/categories.</summary>
public class CategoryTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public CategoryTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Create_WithValidData_Returns201()
    {
        var request = new CategoryRequest { Name = "  Tools  ", Description = "Hand tools" };

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/categories", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        CategoryDto created = await TestHelpers.ReadAsAsync<CategoryDto>(response);
        Assert.Equal("Tools", created.Name);
        Assert.Equal("Hand tools", created.Description);
    }

    [Fact]
    public async Task Create_WithEmptyName_Returns400()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/categories", new CategoryRequest { Name = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails problem = await TestHelpers.ReadAsAsync<ValidationProblemDetails>(response);
        Assert.Contains("Name", problem.Errors.Keys);
    }

    [Fact]
    public async Task Create_WithDuplicateName_IgnoringCase_Returns409()
    {
        string name = "Garden " + Guid.NewGuid().ToString("N")[..6];
        await TestHelpers.CreateCategoryAsync(_client, name);

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/categories",
            new CategoryRequest { Name = name.ToUpperInvariant() });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_IncludesProductCounts()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id));
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id));

        List<CategoryDto> categories = (await _client.GetFromJsonAsync<List<CategoryDto>>("/api/categories"))!;

        Assert.Equal(2, categories.Single(c => c.Id == category.Id).ProductCount);
    }

    [Fact]
    public async Task Update_RenamesCategory()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        string newName = "Renamed " + Guid.NewGuid().ToString("N")[..6];

        HttpResponseMessage response = await _client.PutAsJsonAsync($"/api/categories/{category.Id}",
            new CategoryRequest { Name = newName });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(newName, (await TestHelpers.ReadAsAsync<CategoryDto>(response)).Name);
    }

    [Fact]
    public async Task GetById_UnknownCategory_Returns404()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/categories/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_EmptyCategory_Returns204()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);

        HttpResponseMessage response = await _client.DeleteAsync($"/api/categories/{category.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/categories/{category.Id}")).StatusCode);
    }

    [Fact]
    public async Task Delete_CategoryThatHasProducts_Returns409WithClearMessage()
    {
        CategoryDto category = await TestHelpers.CreateCategoryAsync(_client);
        await TestHelpers.CreateProductAsync(_client, TestHelpers.ValidProductRequest(category.Id));

        HttpResponseMessage response = await _client.DeleteAsync($"/api/categories/{category.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        ProblemDetails problem = await TestHelpers.ReadProblemAsync(response);
        Assert.Contains("still has 1 product(s)", problem.Detail);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/categories/{category.Id}")).StatusCode);
    }
}
