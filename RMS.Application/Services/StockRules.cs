using System.Linq.Expressions;
using RMS.Domain.DEntities;

namespace RMS.Application.Services;

// The one definition of low stock, calculated from the current quantity and the reorder level
// (nothing is stored, so it cannot go stale). The inventory flag, the low-stock list, the dashboard
// count and the live alerts all use it.
public static class StockRules
{
    // Strictly below: stock equal to the level is not low, so a level of 0 is never low.
    public static readonly Expression<Func<InventoryItem, bool>> BelowLevel =
        i => i.StockQuantity < i.ReorderLevel;

    // Inactive items are never flagged, counted or alerted.
    public static readonly Expression<Func<InventoryItem, bool>> Low =
        i => i.IsActive && i.StockQuantity < i.ReorderLevel;

    private static readonly Func<InventoryItem, bool> LowInMemory = Low.Compile();

    public static bool IsLow(InventoryItem item) => LowInMemory(item);
}
