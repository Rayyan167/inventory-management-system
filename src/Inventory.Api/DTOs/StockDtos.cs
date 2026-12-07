using System.ComponentModel.DataAnnotations;
using Inventory.Api.Models;

namespace Inventory.Api.DTOs;

/// <summary>Body of POST /api/products/{id}/stock-in and /stock-out.</summary>
public class StockChangeRequest
{
    /// <summary>Number of units to add or remove. Must be at least 1.</summary>
    [Required]
    [Range(1, 1_000_000, ErrorMessage = "Quantity must be between 1 and 1,000,000.")]
    public int? Quantity { get; set; }

    /// <summary>Optional reason, e.g. "Supplier delivery #4411" or "Order 1032".</summary>
    [StringLength(500)]
    public string? Note { get; set; }
}

/// <summary>One stock movement as returned by the API.</summary>
public class StockMovementDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductSku { get; set; } = string.Empty;
    public StockMovementType Type { get; set; }
    public int Quantity { get; set; }
    public int PreviousQuantity { get; set; }
    public int NewQuantity { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Response of stock-in / stock-out: the movement that was recorded and the updated product.</summary>
public class StockChangeResultDto
{
    public StockMovementDto Movement { get; set; } = new();
    public ProductDto Product { get; set; } = new();
}

/// <summary>Query string of GET /api/products/{id}/stock-movements.</summary>
public class StockMovementQueryParameters
{
    [Range(1, 100_000, ErrorMessage = "page must be between 1 and 100,000.")]
    public int Page { get; set; } = 1;

    /// <summary>Items per page, 1 to 100 (default 20).</summary>
    [Range(1, 100, ErrorMessage = "pageSize must be between 1 and 100.")]
    public int PageSize { get; set; } = 20;
}
