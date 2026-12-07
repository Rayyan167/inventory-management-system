namespace Inventory.Api.Models;

/// <summary>
/// One line in a product's stock history: "on this date, N units came in / went out,
/// and the quantity changed from PreviousQuantity to NewQuantity".
///
/// Movements are append-only: the API has no endpoint to edit or delete them.
/// A mistake is corrected with a new, opposite movement (like an accounting ledger).
/// </summary>
public class StockMovement
{
    public int Id { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    public StockMovementType Type { get; set; }

    /// <summary>Always positive. The Type says whether it was added or removed.</summary>
    public int Quantity { get; set; }

    public int PreviousQuantity { get; set; }

    public int NewQuantity { get; set; }

    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
}
