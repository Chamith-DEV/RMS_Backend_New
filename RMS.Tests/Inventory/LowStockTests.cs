using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Inventory;

public class LowStockTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();
    private readonly RecordingStockAlerts _alerts = new();
    private int _supplierId;

    public LowStockTests()
    {
        using var db = _sqlite.Create();
        var supplier = new Supplier { Name = "Lanka Foods" };
        db.Suppliers.Add(supplier);
        db.SaveChanges();
        _supplierId = supplier.SupplierID;
    }

    public void Dispose() => _sqlite.Dispose();

    // Each call gets its own context, like each request does.
    private async Task<T> Inventory<T>(Func<InventoryService, Task<T>> run)
    {
        using var db = _sqlite.Create();
        return await run(new InventoryService(db, PrintingKit.Audit(db), _alerts,
            NullLogger<InventoryService>.Instance));
    }

    // An item put straight into the database: no alert is sent for it.
    private int Item(decimal stock, decimal level, bool active = true, string name = "Rice")
    {
        using var db = _sqlite.Create();
        var item = new InventoryItem
        {
            ItemCode = $"{name}-{Guid.NewGuid():N}"[..20], Name = name, UnitOfMeasure = "kg",
            StockQuantity = stock, ReorderLevel = level, IsActive = active, SupplierID = _supplierId
        };
        db.InventoryItems.Add(item);
        db.SaveChanges();
        return item.ItemID;
    }

    private async Task<int> Receive(int itemId, decimal quantity)
    {
        var (grn, error) = await Inventory(s => s.CreateGrnAsync(new CreateGrnDto
        {
            SupplierID = _supplierId,
            Items = { new CreateGrnItemDto { ItemID = itemId, Quantity = quantity, UnitCost = 10m } }
        }, 1));
        Assert.Null(error);
        return grn!.GRNID;
    }

    private async Task<ErrorDto?> Reverse(int grnId, int itemId, decimal quantity) =>
        (await Inventory(s => s.ReverseGrnAsync(grnId, new CreateGrnReversalDto
        {
            Reason = "Damaged",
            Items = { new CreateGrnReversalItemDto { ItemID = itemId, QuantityToReverse = quantity } }
        }, 1))).error;

    private async Task<ErrorDto?> Issue(int itemId, decimal quantity) =>
        (await Inventory(s => s.CreateStockIssueAsync(new CreateStockIssueDto
        {
            Department = "Kitchen",
            Items = { new CreateStockIssueItemDto { ItemID = itemId, Quantity = quantity } }
        }, 1))).error;

    private async Task<ErrorDto?> Adjust(int itemId, decimal change) =>
        (await Inventory(s => s.CreateAdjustmentAsync(
            new CreateStockAdjustmentDto { ItemID = itemId, QuantityChange = change, Reason = "Count" }, 1))).error;

    private async Task SetLevel(int itemId, decimal level) =>
        Assert.Null((await Inventory(s => s.UpdateItemAsync(itemId, new UpdateInventoryItemDto
            { Name = "Rice", UnitOfMeasure = "kg", SupplierID = _supplierId, ReorderLevel = level }))).error);

    private async Task SetActive(int itemId, bool active) =>
        Assert.Null((await Inventory(s => s.SetActiveStatusAsync(itemId, active))).error);

    // What was sent since the last call, e.g. "low 3" or "cleared 3".
    private string[] Sent() => _alerts.Take();

    // ---------------- every view agrees ----------------

    [Fact]
    public async Task The_flag_the_list_the_dashboard_and_the_alerts_agree()
    {
        // Made and stocked through the service, so the alerts are the real ones.
        async Task<int> Make(string name, decimal level, decimal stock)
        {
            var (item, error) = await Inventory(s => s.CreateItemAsync(new CreateInventoryItemDto
            {
                ItemCode = name, Name = name, UnitOfMeasure = "kg", ReorderLevel = level,
                SupplierID = _supplierId
            }));
            Assert.Null(error);
            if (stock > 0) await Receive(item!.ItemID, stock);
            return item!.ItemID;
        }

        var below = await Make("Below", level: 10m, stock: 4m);
        await Make("Exactly", level: 10m, stock: 10m);
        await Make("Tomatoes", level: 10m, stock: 70m);
        await Make("ZeroLevel", level: 0m, stock: 0m);
        var inactive = await Make("Retired", level: 5m, stock: 1m);
        await SetActive(inactive, false);

        // Replay the messages: what a screen that only listened would think is low.
        var alerted = new HashSet<int>();
        foreach (var message in Sent())
        {
            var parts = message.Split(' ');
            if (parts[0] == "low") alerted.Add(int.Parse(parts[1]));
            else alerted.Remove(int.Parse(parts[1]));
        }

        var flagged = (await Inventory(s => s.GetAllItemsAsync(includeInactive: true)))
            .Where(i => i.IsLowStock).Select(i => i.ItemID);
        var listed = await Inventory(s => s.GetLowStockItemsAsync());
        using var db = _sqlite.Create();
        var dashboard = await new ReportService(db, TestClock.Colombo()).GetDashboardAsync();

        Assert.Equal([below], listed.Select(i => i.ItemID));
        Assert.Equal([below], flagged);
        Assert.Equal([below], alerted);
        Assert.Equal(1, dashboard.LowStockItemCount);
        Assert.Equal(6m, listed.Single().Shortfall);

        // "Show inactive" lists the retired item as well, but does not call it low.
        var withInactive = await Inventory(s => s.GetLowStockItemsAsync(includeInactive: true));
        Assert.Equal(new[] { below, inactive }.Order(), withInactive.Select(i => i.ItemID).Order());
        Assert.False(withInactive.Single(i => i.ItemID == inactive).IsLowStock);
    }

    // ---------------- each operation ----------------

    [Theory]
    [InlineData(10, new[] { "low" })]   // starts at stock 0, below the level
    [InlineData(0, new string[0])]      // a level of 0 is never low
    public async Task A_new_item_alerts_only_when_it_starts_low(int level, string[] expected)
    {
        var (item, _) = await Inventory(s => s.CreateItemAsync(new CreateInventoryItemDto
        {
            ItemCode = "A", Name = "A", UnitOfMeasure = "kg", ReorderLevel = level, SupplierID = _supplierId
        }));

        Assert.Equal(expected.Select(e => $"{e} {item!.ItemID}"), Sent());
    }

    [Fact]
    public async Task Editing_the_reorder_level_alerts_and_clears()
    {
        var id = Item(stock: 5m, level: 3m);

        await SetLevel(id, 5m);                    // exactly at the level: not low
        Assert.Empty(Sent());

        await SetLevel(id, 6m);
        Assert.Equal([$"low {id}"], Sent());

        await SetLevel(id, 8m);                    // still low: no repeat
        Assert.Empty(Sent());

        await SetLevel(id, 5m);
        Assert.Equal([$"cleared {id}"], Sent());
    }

    [Fact]
    public async Task A_goods_receipt_clears_only_when_the_item_reaches_its_level()
    {
        var id = Item(stock: 2m, level: 10m);

        await Receive(id, 3m);                     // 5: still low
        Assert.Empty(Sent());

        await Receive(id, 5m);                     // 10: at the level
        Assert.Equal([$"cleared {id}"], Sent());

        await Receive(id, 1m);
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task Reversing_a_goods_receipt_alerts_when_the_item_drops_below()
    {
        var id = Item(stock: 8m, level: 10m);
        var grnId = await Receive(id, 6m);         // 14
        Sent();

        Assert.Null(await Reverse(grnId, id, 4m)); // 10
        Assert.Empty(Sent());

        Assert.Null(await Reverse(grnId, id, 1m)); // 9
        Assert.Equal([$"low {id}"], Sent());

        Assert.Null(await Reverse(grnId, id, 1m)); // 8
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task A_stock_issue_alerts_once_when_the_item_drops_below()
    {
        var id = Item(stock: 12m, level: 10m);

        Assert.Null(await Issue(id, 2m));          // 10
        Assert.Empty(Sent());

        Assert.Null(await Issue(id, 1m));          // 9
        Assert.Equal([$"low {id}"], Sent());

        Assert.Null(await Issue(id, 1m));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task An_adjustment_alerts_and_clears()
    {
        var id = Item(stock: 5m, level: 3m);

        Assert.Null(await Adjust(id, -3m));
        Assert.Equal([$"low {id}"], Sent());

        Assert.Null(await Adjust(id, 4m));
        Assert.Equal([$"cleared {id}"], Sent());
    }

    [Fact]
    public async Task Deactivating_clears_and_reactivating_alerts_a_below_level_item()
    {
        var id = Item(stock: 1m, level: 3m);

        await SetActive(id, false);
        Assert.Equal([$"cleared {id}"], Sent());

        // Nothing is sent for an inactive item, whatever happens to it.
        Assert.Null(await Adjust(id, 5m));
        Assert.Null(await Adjust(id, -5m));
        await SetLevel(id, 4m);
        Assert.Empty(Sent());

        await SetActive(id, true);
        Assert.Equal([$"low {id}"], Sent());
    }

    [Fact]
    public async Task A_rejected_operation_sends_nothing()
    {
        var id = Item(stock: 12m, level: 10m);

        Assert.NotNull(await Issue(id, 100m));
        Assert.NotNull(await Adjust(id, -100m));

        Assert.Empty(Sent());
    }

    [Fact]
    public async Task A_failing_alert_does_not_fail_a_saved_change()
    {
        var id = Item(stock: 12m, level: 10m);
        _alerts.Fail = true;

        Assert.Null(await Issue(id, 5m));

        using var db = _sqlite.Create();
        Assert.Equal(7m, db.InventoryItems.Single(i => i.ItemID == id).StockQuantity);
    }
}
