using Inventory.Api.Data;
using Inventory.Api.DTOs;
using Inventory.Api.Exceptions;
using Inventory.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Services;

/// <summary>
/// Business logic for categories. Controllers call these methods; errors are reported by
/// throwing AppException (404 / 409), which ExceptionHandlingMiddleware turns into ProblemDetails.
/// </summary>
public class CategoryService
{
    private readonly AppDbContext _db;

    public CategoryService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<CategoryDto>> GetAllAsync()
    {
        return await _db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto
            {
                Id = c.Id,
                Name = c.Name,
                Description = c.Description,
                ProductCount = c.Products.Count // becomes a COUNT(*) sub-query in SQL
            })
            .ToListAsync();
    }

    public async Task<CategoryDto> GetByIdAsync(int id)
    {
        CategoryDto? category = await _db.Categories
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CategoryDto
            {
                Id = c.Id,
                Name = c.Name,
                Description = c.Description,
                ProductCount = c.Products.Count
            })
            .FirstOrDefaultAsync();

        return category ?? throw AppException.NotFound($"Category {id} was not found.");
    }

    public async Task<CategoryDto> CreateAsync(CategoryRequest request)
    {
        string name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, excludeCategoryId: null);

        var category = new Category
        {
            Name = name,
            Description = EmptyToNull(request.Description)
        };

        _db.Categories.Add(category);
        await _db.SaveChangesAsync();

        return new CategoryDto { Id = category.Id, Name = category.Name, Description = category.Description };
    }

    public async Task<CategoryDto> UpdateAsync(int id, CategoryRequest request)
    {
        Category category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id)
                            ?? throw AppException.NotFound($"Category {id} was not found.");

        string name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, excludeCategoryId: id);

        category.Name = name;
        category.Description = EmptyToNull(request.Description);
        await _db.SaveChangesAsync();

        return await GetByIdAsync(id);
    }

    public async Task DeleteAsync(int id)
    {
        Category category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id)
                            ?? throw AppException.NotFound($"Category {id} was not found.");

        // Checked here to give a clear message. The foreign key (DeleteBehavior.Restrict)
        // would also refuse the delete at database level.
        int productCount = await _db.Products.CountAsync(p => p.CategoryId == id);
        if (productCount > 0)
        {
            throw AppException.Conflict(
                $"Category '{category.Name}' still has {productCount} product(s). " +
                "Move those products to another category or delete them first.");
        }

        _db.Categories.Remove(category);
        await _db.SaveChangesAsync();
    }

    private async Task EnsureNameIsUniqueAsync(string name, int? excludeCategoryId)
    {
        string lowerName = name.ToLower();

        bool exists = await _db.Categories.AnyAsync(c =>
            c.Name.ToLower() == lowerName &&
            (excludeCategoryId == null || c.Id != excludeCategoryId));

        if (exists)
        {
            throw AppException.Conflict($"A category named '{name}' already exists.");
        }
    }

    private static string? EmptyToNull(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
