using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Inventory;

// Unit changes, inactive items, adjustments and the error codes.
public class InventoryRuleTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();
    private readonly RecordingStockAlerts _alerts = new();
    private readonly int _supplierId;

    public InventoryRuleTests()
    {
        using var db = _sqlite.Create();
        var supplier = new Supplier { Name = "Lanka Foods" };
        db.Suppliers.Add(supplier);
        db.SaveChanges();
        _supplierId = supplier.SupplierID;
    }

    public void Dispose() => _sqlite.Dispose();

    private async Task<T> Inventory<T>(Func<InventoryService, Task<T>> run)
    {
        using var db = _sqlite.Create();
        return await run(new InventoryService(db, PrintingKit.Audit(db), _alerts,
            NullLogger<InventoryService>.Instance));
    }

    private int Item(decimal stock = 0m, bool active = true, string code = "RICE")
    {
        using var db = _sqlite.Create();
        var item = new InventoryItem
        {
            ItemCode = code, Name = "Rice", UnitOfMeasure = "kg", StockQuantity = stock,
            IsActive = active, SupplierID = _supplierId
        };
        db.InventoryItems.Add(item);
        db.SaveChanges();
        return item.ItemID;
    }

    private async Task<ErrorDto?> Unit(int itemId, string unit) =>
        (await Inventory(s => s.UpdateItemAsync(itemId, new UpdateInventoryItemDto
            { Name = "Rice", UnitOfMeasure = unit, SupplierID = _supplierId }))).error;

    private async Task<ErrorDto?> Issue(int itemId, decimal quantity) =>
        (await Inventory(s => s.CreateStockIssueAsync(new CreateStockIssueDto
        {
            Department = "Kitchen",
            Items = { new CreateStockIssueItemDto { ItemID = itemId, Quantity = quantity } }
        }, 1))).error;

    private async Task<ErrorDto?> Adjust(int itemId, decimal change) =>
        (await Inventory(s => s.CreateAdjustmentAsync(
            new CreateStockAdjustmentDto { ItemID = itemId, QuantityChange = change, Reason = "Count" }, 1))).error;

    private decimal Stock(int itemId)
    {
        using var db = _sqlite.Create();
        return db.InventoryItems.Single(i => i.ItemID == itemId).StockQuantity;
    }

    // ---------------- unit of measure ----------------

    [Fact]
    public async Task The_unit_can_change_while_there_is_no_stock_and_no_history()
    {
        var id = Item();

        Assert.Null(await Unit(id, "g"));
    }

    [Fact]
    public async Task The_unit_cannot_change_once_there_is_stock()
    {
        var id = Item(stock: 3m);

        Assert.Equal("UNIT_CHANGE_NOT_ALLOWED", (await Unit(id, "g"))!.Code);
        Assert.Null(await Unit(id, " KG "));   // the same unit written differently
    }

    [Theory]
    [InlineData("grn")]
    [InlineData("issue")]
    [InlineData("adjustment")]
    [InlineData("reversal")]
    public async Task The_unit_cannot_change_once_there_is_history_even_at_zero_stock(string history)
    {
        var id = Item();
        using (var db = _sqlite.Create())
        {
            object row = history switch
            {
                "grn" => new GRNItem { GRNID = 1, ItemID = id, Quantity = 1m },
                "issue" => new StockIssueItem { StockIssueID = 1, ItemID = id, Quantity = 1m },
                "adjustment" => new StockAdjustment { ItemID = id, QuantityChange = 1m, AdjustedByStaffID = 1, Reason = "x" },
                _ => new GrnReversalItem { ReversalID = 1, ItemID = id, QuantityReversed = 1m }
            };
            db.Add(row);
            db.SaveChanges();
        }

        Assert.Equal("UNIT_CHANGE_NOT_ALLOWED", (await Unit(id, "g"))!.Code);
    }

    // ---------------- inactive items ----------------

    [Fact]
    public async Task Stock_cannot_be_issued_from_an_inactive_item()
    {
        var id = Item(stock: 10m, active: false);

        Assert.Equal("ITEM_INACTIVE", (await Issue(id, 1m))!.Code);

        Assert.Equal(10m, Stock(id));
        using var db = _sqlite.Create();
        Assert.Empty(db.StockIssues);
        Assert.Null(await Adjust(id, -10m));   // writing it off is still possible
    }

    // ---------------- adjustment ----------------

    [Fact]
    public async Task An_adjustment_changes_stock_and_records_it()
    {
        var id = Item(stock: 5m);

        Assert.Null(await Adjust(id, -2m));

        Assert.Equal(3m, Stock(id));
        using var db = _sqlite.Create();
        Assert.Equal(-2m, db.StockAdjustments.Single().QuantityChange);
        Assert.Equal(AuditActions.StockAdjusted, db.AuditLogs.Single().ActionType);
    }

    [Fact]
    public async Task A_refused_adjustment_saves_nothing()
    {
        var id = Item(stock: 5m);

        Assert.Equal("INSUFFICIENT_STOCK", (await Adjust(id, -6m))!.Code);
        Assert.Equal("INVALID_QUANTITY", (await Adjust(id, 0m))!.Code);
        Assert.Equal("ITEM_NOT_FOUND", (await Adjust(999, 1m))!.Code);

        Assert.Equal(5m, Stock(id));
        using var db = _sqlite.Create();
        Assert.Empty(db.StockAdjustments);
    }

    // ---------------- codes ----------------

    [Fact]
    public async Task Every_inventory_error_has_a_code()
    {
        var id = Item(stock: 1m);

        async Task<string> Create(string code, string name, int supplierId) =>
            (await Inventory(s => s.CreateItemAsync(new CreateInventoryItemDto
                { ItemCode = code, Name = name, UnitOfMeasure = "kg", SupplierID = supplierId }))).error!.Code!;

        Assert.Equal("VALIDATION_ERROR", await Create("A", " ", _supplierId));
        Assert.Equal("SUPPLIER_NOT_FOUND", await Create("A", "A", 999));
        Assert.Equal("ITEM_CODE_TAKEN", await Create("RICE", "A", _supplierId));
        Assert.Equal("ITEM_NOT_FOUND", (await Unit(999, "kg"))!.Code);
        Assert.Equal("INSUFFICIENT_STOCK", (await Issue(id, 5m))!.Code);
        Assert.Equal("INVALID_QUANTITY", (await Issue(id, 0m))!.Code);
        Assert.Equal("ITEM_NOT_FOUND", (await Issue(999, 1m))!.Code);
        Assert.Equal("ITEM_NOT_FOUND", (await Inventory(s => s.SetActiveStatusAsync(999, false))).error!.Code);
        Assert.Equal("GRN_NOT_FOUND", (await Inventory(s => s.ReverseGrnAsync(999,
            new CreateGrnReversalDto { Reason = "x" }, 1))).error!.Code);
        Assert.Equal("REASON_REQUIRED", (await Inventory(s => s.ReverseGrnAsync(1,
            new CreateGrnReversalDto(), 1))).error!.Code);
        Assert.Equal("VALIDATION_ERROR", (await Inventory(s => s.CreateGrnAsync(
            new CreateGrnDto { SupplierID = _supplierId }, 1))).error!.Code);
    }
}
