using Microsoft.EntityFrameworkCore;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Billing;

// An order keeps the tax it was created with. Seed: one active tax setting, "Default (No Tax)" at 0 %.
public class TaxSnapshotTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private void SetActiveRate(decimal rate, string name = "Changed")
    {
        using var db = _sqlite.Create();
        var setting = db.TaxSettings.Single(t => t.IsActive);
        setting.Rate = rate;
        setting.Name = name;
        db.SaveChanges();
    }

    private async Task<RMS.Application.DTOs.OrderBillTotals> CalculateAsync(int orderId)
    {
        using var db = _sqlite.Create();
        var totals = await new BillingCalculator(db).CalculateAsync(orderId);
        Assert.NotNull(totals);
        return totals!;
    }

    private int Seeded(OrderBuilder builder)
    {
        using var db = _sqlite.Create();
        return builder.Build(db).OrderID;
    }

    [Fact]
    public async Task CalculateAsync_OpenOrderWithTaxName_KeepsItsRateWhenTheActiveRateChanges()
    {
        var id = Seeded(Seed.Order().WithTax("VAT", 10m).Item(100m));

        SetActiveRate(25m);   // the owner changes the tax after the order was created

        var t = await CalculateAsync(id);
        Assert.Equal(10m, t.TaxRate);
        Assert.Equal(10m, t.TaxAmount);
        Assert.Equal("VAT", t.TaxSettingName);
    }

    [Fact]
    public async Task CalculateAsync_LegacyOpenOrderWithoutTaxName_FollowsTheCurrentRate()
    {
        var id = Seeded(Seed.Order().LegacyTax().Item(100m));

        SetActiveRate(15m, "Standard");
        var first = await CalculateAsync(id);
        Assert.Equal(15m, first.TaxAmount);

        SetActiveRate(5m, "Reduced");
        var second = await CalculateAsync(id);
        Assert.Equal(5m, second.TaxAmount);
        Assert.Equal("Reduced", second.TaxSettingName);
    }

    [Fact]
    public async Task CalculateAsync_PaidOrderWithClosingSnapshot_IsFrozenWhenTheActiveRateChanges()
    {
        // Charged: 100 + 10 tax = 110, paid in full.
        var id = Seeded(Seed.Order().WithTax("VAT", 10m).Item(100m)
            .Snapshot(subtotal: 100m, itemDiscount: 0m, orderDiscount: 0m, taxAmount: 10m)
            .Total(110m).PaidAt(Now).Payment(110m, Now));

        SetActiveRate(50m);

        var t = await CalculateAsync(id);
        Assert.Equal(10m, t.TaxRate);
        Assert.Equal(10m, t.TaxAmount);
        Assert.Equal(110m, t.GrandTotal);
        Assert.Equal(0m, t.Remaining);
    }

    [Fact]
    public async Task CalculateAsync_LegacyPaidOrderWithSnapshotButNoTaxName_ReportsTheChargedRateNotTheCurrentOne()
    {
        // Paid before the tax-name column existed: snapshot rate 8 %, no TaxName.
        var id = Seeded(Seed.Order().LegacyTax().Item(100m)
            .Snapshot(subtotal: 100m, itemDiscount: 0m, orderDiscount: 0m, taxAmount: 8m)
            .Total(108m).PaidAt(Now).Payment(108m, Now));
        using (var db = _sqlite.Create())
        {
            var o = db.Orders.Single(x => x.OrderID == id);
            o.TaxRate = 8m;
            db.SaveChanges();
        }

        SetActiveRate(30m, "Much later");

        var t = await CalculateAsync(id);
        Assert.Equal(8m, t.TaxRate);
        Assert.Equal(8m, t.TaxAmount);
        Assert.Equal(108m, t.GrandTotal);
        Assert.Equal("Tax 8%", t.TaxSettingName);   // the active setting no longer matches, so the name is not borrowed
    }
}
