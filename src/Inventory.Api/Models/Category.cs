namespace Inventory.Api.Models;

/// <summary>
/// A group of products, e.g. "Electronics" or "Office Supplies".
/// A category cannot be deleted while products still belong to it (see AppDbContext: DeleteBehavior.Restrict).
/// </summary>
public class Category
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    // Navigation property: all products in this category (one-to-many).
    public List<Product> Products { get; set; } = new();
}
