using Microsoft.AspNetCore.SignalR;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Hubs;

// Sends to the connected Admin and Storekeeper screens (see StockAlertHub).
public class StockAlertNotifier : IStockAlertNotifier
{
    private readonly IHubContext<StockAlertHub> _hub;
    private readonly ILogger<StockAlertNotifier> _logger;

    public StockAlertNotifier(IHubContext<StockAlertHub> hub, ILogger<StockAlertNotifier> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    // The payload carries the item's own unit, so the alert reads correctly for kg or pcs.
    public Task LowAsync(InventoryItemDto item) =>
        _hub.Clients.Group("StockAlerts").TrySendAsync(_logger, "LowStockAlert", item);

    public Task ClearedAsync(int itemID) =>
        _hub.Clients.Group("StockAlerts").TrySendAsync(_logger, "LowStockCleared", new { itemID });
}
