using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// Told only when an item crosses: into low stock, or back out of it. Called after the change is
// saved, so an implementation must not throw.
public interface IStockAlertNotifier
{
    Task LowAsync(InventoryItemDto item);

    Task ClearedAsync(int itemID);
}
