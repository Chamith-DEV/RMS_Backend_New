using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;
using RMS.Tests.Support;

namespace RMS.Tests.Orders;

// The real CancelOrderAsync: optional reason, and what happens to the dine-in table.
// Seed: tables 1..3; the builder puts every dine-in order on table 1.
public class CancelOrderTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private sealed class Cashier : IAuditContext
    {
        public AuditActor? Actor => new(2, "cashier", "Cashier");
        public string? ClientIp => null;
    }

    // The number services are not used by cancel. The scope factory is only used by best-effort audit rows.
    private static OrderService Service(RMSDbContext db)
    {
        var audit = new AuditService(db, new Cashier(), null!, NullLogger<AuditService>.Instance);
        return new OrderService(db, null!, null!, new BillingCalculator(db), TestClock.Colombo(),
            new SettingsService(db, audit), audit);
    }

    private void SetTable(TableStatus status)
    {
        using var db = _sqlite.Create();
        db.RestaurantTables.Single(t => t.TableID == 1).Status = status;
        db.SaveChanges();
    }

    private TableStatus TableStatusNow()
    {
        using var db = _sqlite.Create();
        return db.RestaurantTables.Single(t => t.TableID == 1).Status;
    }

    private int DineInOrder(DateTime? paidAt = null, bool cancelled = false)
    {
        using var db = _sqlite.Create();
        var builder = Seed.Order().DineIn();
        if (paidAt != null) builder.PaidAt(paidAt.Value);
        var order = builder.Build(db);
        if (cancelled)
        {
            order.CancelledAt = DateTime.UtcNow;
            db.SaveChanges();
        }
        return order.OrderID;
    }

    private async Task<ErrorDto?> CancelAsync(int orderId, string? reason)
    {
        using var db = _sqlite.Create();
        var (_, _, error) = await Service(db).CancelOrderAsync(orderId, new CancelOrderDto { Reason = reason }, 2);
        return error;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Cancel_without_a_reason_succeeds_and_stores_null(string? reason)
    {
        var orderId = DineInOrder();

        Assert.Null(await CancelAsync(orderId, reason));

        using var db = _sqlite.Create();
        var order = db.Orders.Single(o => o.OrderID == orderId);
        Assert.NotNull(order.CancelledAt);
        Assert.Null(order.CancelReason);
        Assert.Equal($"Cancelled order #{orderId}", db.AuditLogs.Single().Summary);
    }

    [Fact]
    public async Task A_reason_is_trimmed_stored_and_audited()
    {
        var orderId = DineInOrder();

        Assert.Null(await CancelAsync(orderId, "  guest left  "));

        using var db = _sqlite.Create();
        Assert.Equal("guest left", db.Orders.Single(o => o.OrderID == orderId).CancelReason);
        Assert.Equal($"Cancelled order #{orderId}: guest left", db.AuditLogs.Single().Summary);
    }

    [Fact]
    public async Task A_reason_over_500_characters_is_rejected_and_nothing_changes()
    {
        SetTable(TableStatus.Occupied);
        var orderId = DineInOrder();

        var error = await CancelAsync(orderId, new string('x', 501));

        Assert.Equal("REASON_TOO_LONG", error?.Code);
        using var db = _sqlite.Create();
        Assert.Null(db.Orders.Single(o => o.OrderID == orderId).CancelledAt);
        Assert.Equal(TableStatus.Occupied, TableStatusNow());
    }

    [Fact]
    public async Task Cancelling_the_only_order_frees_the_table()
    {
        SetTable(TableStatus.Occupied);

        Assert.Null(await CancelAsync(DineInOrder(), null));

        Assert.Equal(TableStatus.Available, TableStatusNow());
    }

    [Fact]
    public async Task Another_active_order_keeps_the_table_occupied_until_it_is_cancelled_too()
    {
        SetTable(TableStatus.Occupied);
        var first = DineInOrder();
        var second = DineInOrder();

        Assert.Null(await CancelAsync(first, null));
        Assert.Equal(TableStatus.Occupied, TableStatusNow());

        Assert.Null(await CancelAsync(second, null));
        Assert.Equal(TableStatus.Available, TableStatusNow());
    }

    [Fact]
    public async Task Paid_and_cancelled_orders_do_not_hold_the_table()
    {
        SetTable(TableStatus.Occupied);
        DineInOrder(paidAt: DateTime.UtcNow);
        DineInOrder(cancelled: true);

        Assert.Null(await CancelAsync(DineInOrder(), null));

        Assert.Equal(TableStatus.Available, TableStatusNow());
    }

    [Fact]
    public async Task Cancelling_a_takeaway_order_leaves_tables_alone()
    {
        SetTable(TableStatus.Occupied);
        int orderId;
        using (var db = _sqlite.Create())
            orderId = Seed.Order().Build(db).OrderID;

        Assert.Null(await CancelAsync(orderId, null));

        Assert.Equal(TableStatus.Occupied, TableStatusNow());
    }
}
