using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;
using RMS.Tests.Support;

namespace RMS.Tests.Inventory;

public class SupplierTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static SupplierService Suppliers(RMSDbContext db) => new(db, PrintingKit.Audit(db));
    private static InventoryService Inventory(RMSDbContext db) =>
        new(db, PrintingKit.Audit(db), new RecordingStockAlerts(), NullLogger<InventoryService>.Instance);

    private async Task<(SupplierDto? supplier, ErrorDto? error)> Create(CreateSupplierDto dto)
    {
        using var db = _sqlite.Create();
        return await Suppliers(db).CreateAsync(dto);
    }

    private async Task<(SupplierDto? supplier, ErrorDto? error)> Update(int id, CreateSupplierDto dto)
    {
        using var db = _sqlite.Create();
        return await Suppliers(db).UpdateAsync(id, dto);
    }

    private async Task<(SupplierDto? supplier, ErrorDto? error)> SetActive(int id, bool active)
    {
        using var db = _sqlite.Create();
        return await Suppliers(db).SetActiveAsync(id, active);
    }

    private async Task<int> Named(string name) => (await Create(new CreateSupplierDto { Name = name })).supplier!.SupplierID;

    private List<string> Audited()
    {
        using var db = _sqlite.Create();
        return db.AuditLogs.OrderBy(a => a.AuditLogID).Select(a => a.ActionType).ToList();
    }

    // ---------------- validation ----------------

    [Fact]
    public async Task Create_trims_stores_every_field_and_starts_active()
    {
        var (supplier, error) = await Create(new CreateSupplierDto
        {
            Name = "  Lanka Foods  ", ContactPerson = " Nimal ", Phone = "077 123", Email = "a@b.lk",
            Address = "12 Main St", Notes = "  "
        });

        Assert.Null(error);
        Assert.Equal(("Lanka Foods", "Nimal", "12 Main St", (string?)null, true),
            (supplier!.Name, supplier.ContactPerson, supplier.Address, supplier.Notes, supplier.IsActive));
    }

    [Theory]
    [InlineData(null, null, "SUPPLIER_NAME_REQUIRED")]
    [InlineData("   ", null, "SUPPLIER_NAME_REQUIRED")]
    [InlineData("A", "not-an-email", "SUPPLIER_EMAIL_INVALID")]
    public async Task Invalid_input_is_refused_with_a_code(string? name, string? email, string code)
    {
        var (_, error) = await Create(new CreateSupplierDto { Name = name, Email = email });

        Assert.Equal(code, error!.Code);
    }

    [Fact]
    public async Task Over_long_text_is_refused()
    {
        Assert.Equal("SUPPLIER_FIELD_TOO_LONG",
            (await Create(new CreateSupplierDto { Name = new string('x', 201) })).error!.Code);
        Assert.Equal("SUPPLIER_FIELD_TOO_LONG",
            (await Create(new CreateSupplierDto { Name = "A", Phone = new string('1', 31) })).error!.Code);
    }

    [Fact]
    public async Task Names_are_unique_ignoring_case_and_spaces_but_a_supplier_keeps_its_own()
    {
        var first = await Named("Lanka Foods");
        var second = await Named("Other");

        Assert.Equal("SUPPLIER_NAME_TAKEN", (await Create(new CreateSupplierDto { Name = " lanka FOODS " })).error!.Code);
        Assert.Equal("SUPPLIER_NAME_TAKEN", (await Update(second, new CreateSupplierDto { Name = "LANKA FOODS" })).error!.Code);
        Assert.Null((await Update(first, new CreateSupplierDto { Name = "Lanka foods", Phone = "1" })).error);
    }

    [Fact]
    public async Task An_unknown_supplier_is_not_found()
    {
        Assert.Equal("SUPPLIER_NOT_FOUND", (await Update(999, new CreateSupplierDto { Name = "A" })).error!.Code);
        Assert.Equal("SUPPLIER_NOT_FOUND", (await SetActive(999, false)).error!.Code);
    }

    // ---------------- audit ----------------

    [Fact]
    public async Task Every_change_is_audited_and_an_unchanged_save_is_not()
    {
        var id = await Named("Lanka Foods");
        await Update(id, new CreateSupplierDto { Name = "Lanka Foods" });                // nothing changed
        await Update(id, new CreateSupplierDto { Name = "Lanka Foods", Phone = "1" });
        await SetActive(id, false);
        await SetActive(id, false);                                                     // already inactive
        await SetActive(id, true);

        Assert.Equal(new[]
        {
            AuditActions.SupplierCreated, AuditActions.SupplierUpdated,
            AuditActions.SupplierDeactivated, AuditActions.SupplierActivated
        }, Audited());
    }

    // ---------------- inactive suppliers and history ----------------

    private async Task<(GrnDto? grn, ErrorDto? error)> Receive(int supplierId)
    {
        using var db = _sqlite.Create();
        var item = db.InventoryItems.FirstOrDefault();
        if (item == null)
        {
            item = new InventoryItem { ItemCode = "RICE", Name = "Rice", UnitOfMeasure = "kg", SupplierID = supplierId };
            db.InventoryItems.Add(item);
            db.SaveChanges();
        }

        return await Inventory(db).CreateGrnAsync(new CreateGrnDto
        {
            SupplierID = supplierId,
            Items = { new CreateGrnItemDto { ItemID = item.ItemID, Quantity = 2m, UnitCost = 10m } }
        }, 1);
    }

    [Fact]
    public async Task A_goods_receipt_keeps_the_name_it_was_received_under()
    {
        var id = await Named("Old Name");
        var (grn, error) = await Receive(id);
        Assert.Null(error);

        await Update(id, new CreateSupplierDto { Name = "New Name" });
        await SetActive(id, false);

        using var db = _sqlite.Create();
        Assert.Equal("Old Name", (await Inventory(db).GetGrnByIdAsync(grn!.GRNID))!.SupplierName);
    }

    [Fact]
    public async Task A_receipt_written_before_names_were_stored_shows_the_current_name()
    {
        var id = await Named("Lanka Foods");
        var (grn, _) = await Receive(id);
        using (var db = _sqlite.Create())
        {
            db.GRNs.Single().SupplierName = null;
            db.SaveChanges();
        }

        using var check = _sqlite.Create();
        Assert.Equal("Lanka Foods", (await Inventory(check).GetGrnByIdAsync(grn!.GRNID))!.SupplierName);
    }

    [Fact]
    public async Task An_inactive_supplier_cannot_receive_goods_or_get_new_items()
    {
        var active = await Named("Active");
        var inactive = await Named("Inactive");
        await SetActive(inactive, false);

        Assert.Equal(InventoryService.SupplierInactiveMessage, (await Receive(inactive)).error!.Message);

        using var db = _sqlite.Create();
        var created = await Inventory(db).CreateItemAsync(new CreateInventoryItemDto
            { ItemCode = "A", Name = "A", UnitOfMeasure = "kg", SupplierID = inactive });
        Assert.Equal(InventoryService.SupplierInactiveMessage, created.error!.Message);
        Assert.Equal("Active", (await Suppliers(db).GetAllAsync()).Single(s => s.SupplierID == active).Name);
    }

    [Fact]
    public async Task An_item_already_linked_can_be_edited_but_not_moved_to_an_inactive_supplier()
    {
        var current = await Named("Current");
        var other = await Named("Other");
        int itemId;
        using (var db = _sqlite.Create())
            itemId = (await Inventory(db).CreateItemAsync(new CreateInventoryItemDto
                { ItemCode = "A", Name = "A", UnitOfMeasure = "kg", SupplierID = current })).item!.ItemID;
        await SetActive(current, false);
        await SetActive(other, false);

        async Task<ErrorDto?> Edit(int supplierId)
        {
            using var db = _sqlite.Create();
            return (await Inventory(db).UpdateItemAsync(itemId,
                new UpdateInventoryItemDto { Name = "B", UnitOfMeasure = "kg", SupplierID = supplierId })).error;
        }

        Assert.Null(await Edit(current));
        Assert.Equal(InventoryService.SupplierInactiveMessage, (await Edit(other))!.Message);
    }
}
