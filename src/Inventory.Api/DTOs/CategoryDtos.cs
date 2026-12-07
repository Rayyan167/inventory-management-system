using System.ComponentModel.DataAnnotations;

namespace Inventory.Api.DTOs;

/// <summary>Body of POST /api/categories and PUT /api/categories/{id}.</summary>
public class CategoryRequest
{
    [Required]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }
}

/// <summary>What the API returns for a category.</summary>
public class CategoryDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>How many products are in this category (a category with products cannot be deleted).</summary>
    public int ProductCount { get; set; }
}
