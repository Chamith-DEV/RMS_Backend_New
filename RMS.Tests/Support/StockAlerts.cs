using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.Tests.Support;

public sealed class RecordingStockAlerts : IStockAlertNotifier
{
    private readonly List<string> _sent = [];

    public bool Fail { get; set; }

    public Task LowAsync(InventoryItemDto item) => Record($"low {item.ItemID}");

    public Task ClearedAsync(int itemID) => Record($"cleared {itemID}");

    // Returns what was sent since the last call.
    public string[] Take()
    {
        var sent = _sent.ToArray();
        _sent.Clear();
        return sent;
    }

    private Task Record(string message)
    {
        if (Fail) throw new InvalidOperationException("hub down");
        _sent.Add(message);
        return Task.CompletedTask;
    }
}
