namespace Inventory.Api.Models;

/// <summary>
/// Stored in the database as text ("StockIn" / "StockOut") instead of 0 / 1,
/// so the table is readable and adding a new value later cannot shift existing numbers.
/// </summary>
public enum StockMovementType
{
    StockIn,
    StockOut
}
