using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;
using RMS.Tests.Support;

namespace RMS.Tests.Reservations;

// Reservation fee, reservation -> order, and the table hold window, through the real services.
// Bookings are Colombo wall-clock values; "now" is set in UTC (Colombo = UTC+5:30).
// Seed: tables 1..3, staff 1 (admin) and 2.
public class ReservationFlowTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();
    private static readonly DateOnly Day = new(2026, 12, 10);
    private static readonly TimeOnly SevenPm = new(19, 0);

    // 19:00 in Colombo on 10 Dec is 13:30 UTC.
    private static readonly DateTime SevenPmUtc = new(2026, 12, 10, 13, 30, 0, DateTimeKind.Utc);

    private readonly MovableClock _clock = new(SevenPmUtc);

    public void Dispose() => _sqlite.Dispose();

    private sealed class MovableClock : BusinessClock
    {
        private DateTime _now;

        public MovableClock(DateTime now) : base(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Restaurant:TimeZoneId"] = "Asia/Colombo" })
            .Build()) => _now = now;

        public override DateTime UtcNow => _now;
        public void Set(DateTime utc) => _now = utc;
    }

    // The real number service uses SQL Server syntax.
    private sealed class Numbers : IDailyOrderNumberService
    {
        private static int _last;
        public Task<(int dailyOrderNumber, DateOnly businessDate)> GetNextAsync() =>
            Task.FromResult((Interlocked.Increment(ref _last), Day));
    }

    private sealed class Admin : IAuditContext
    {
        public AuditActor? Actor => new(1, "admin", "Admin");
        public string? ClientIp => null;
    }

    private static AuditService Audit(RMSDbContext db) =>
        new(db, new Admin(), null!, NullLogger<AuditService>.Instance);

    private OrderService Orders(RMSDbContext db) =>
        new(db, new Numbers(), null!, new BillingCalculator(db), _clock,
            new SettingsService(db, Audit(db)), Audit(db));

    private ReservationService Reservations(RMSDbContext db) => new(db, _clock, Audit(db));

    // ---------------- helpers ----------------

    private int Booking(ReservationStatus status = ReservationStatus.Confirmed, decimal fee = 0,
        int tableId = 1, DateOnly? date = null, TimeOnly? time = null)
    {
        using var db = _sqlite.Create();
        // Not Seed.Reservation: it reuses one phone number, which is unique.
        var customer = new Customer { Name = "Test Customer", Phone = $"07710000{db.Customers.Count():00}" };
        db.Customers.Add(customer);
        db.SaveChanges();
        var r = new Reservation
        {
            CustomerID = customer.CustomerID, TableID = tableId, CreatedByStaffID = 2,
            ReservationDate = date ?? Day, ReservationTime = time ?? SevenPm,
            Status = status, ReservationFee = fee
        };
        db.Reservations.Add(r);
        db.SaveChanges();
        return r.ReservationID;
    }

    private void SetFee(decimal fee)
    {
        using var db = _sqlite.Create();
        db.RestaurantSettings.Single().ReservationFee = fee;
        db.SaveChanges();
    }

    private async Task<(OrderDto? order, ErrorDto? error)> WalkIn(int tableId = 1,
        bool overrideHold = false, bool isAdmin = false)
    {
        using var db = _sqlite.Create();
        return await Orders(db).CreateDineInOrderAsync(
            new CreateDineInOrderDto { TableID = tableId, OverrideReservation = overrideHold }, 1, isAdmin);
    }

    private async Task<(OrderDto? order, bool created, ErrorDto? error)> FromBooking(int reservationId)
    {
        using var db = _sqlite.Create();
        return await Orders(db).CreateOrderForReservationAsync(reservationId, 2);
    }

    private async Task<TableReservationDto?> TableHold(int tableId = 1, string role = "Admin")
    {
        using var db = _sqlite.Create();
        return (await Reservations(db).GetTableByIdAsync(tableId, role))!.Reservation;
    }

    private ReservationStatus StatusOf(int id)
    {
        using var db = _sqlite.Create();
        return db.Reservations.Single(r => r.ReservationID == id).Status;
    }

    private TableStatus TableStatusOf(int id = 1)
    {
        using var db = _sqlite.Create();
        return db.RestaurantTables.Single(t => t.TableID == id).Status;
    }

    private async Task<OrderBillTotals> BillOf(int orderId)
    {
        using var db = _sqlite.Create();
        return (await new BillingCalculator(db).CalculateAsync(orderId))!;
    }

    // ---------------- window, across the Colombo / UTC conversion ----------------

    [Theory]
    [InlineData(-61, null, false)]
    [InlineData(-60, "Upcoming", true)]
    [InlineData(-1, "Upcoming", true)]
    [InlineData(0, "Due", true)]
    [InlineData(15, "Due", true)]
    [InlineData(16, "Overdue", false)]
    [InlineData(119, "Overdue", false)]
    [InlineData(120, null, false)]
    public async Task The_table_state_follows_the_booking_time(int minutesFromBooking, string? state, bool blocked)
    {
        Booking();
        _clock.Set(SevenPmUtc.AddMinutes(minutesFromBooking));

        var hold = await TableHold();
        var (order, error) = await WalkIn();

        Assert.Equal(state, hold?.State);
        Assert.Equal(blocked, hold?.Blocked ?? false);
        if (blocked)
        {
            Assert.Equal("TABLE_RESERVED", error?.Code);
            Assert.Equal(TableStatus.Available, TableStatusOf());
        }
        else Assert.NotNull(order);
    }

    [Fact]
    public async Task The_booking_time_is_Colombo_time_not_UTC()
    {
        Booking();

        // 19:00 UTC would be 00:30 the next day in Colombo: long past.
        _clock.Set(new DateTime(2026, 12, 10, 19, 0, 0, DateTimeKind.Utc));
        Assert.Null(await TableHold());

        _clock.Set(TestClock.ColomboLocalToUtc(2026, 12, 10, 18, 30));
        Assert.Equal("Upcoming", (await TableHold())?.State);
    }

    [Fact]
    public async Task A_booking_just_after_midnight_holds_the_table_the_evening_before()
    {
        Booking(date: new DateOnly(2026, 12, 11), time: new TimeOnly(0, 30));
        _clock.Set(TestClock.ColomboLocalToUtc(2026, 12, 10, 23, 45));

        var (_, error) = await WalkIn();

        Assert.Equal("TABLE_RESERVED", error?.Code);
    }

    [Theory]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.NoShow)]
    public async Task A_closed_booking_holds_nothing(ReservationStatus status)
    {
        Booking(status);

        var (order, _) = await WalkIn();

        Assert.NotNull(order);
    }

    [Fact]
    public async Task An_admin_can_override_the_hold_and_it_is_audited()
    {
        var id = Booking();

        var (order, error) = await WalkIn(overrideHold: true, isAdmin: true);

        Assert.Null(error);
        Assert.NotNull(order);
        using var db = _sqlite.Create();
        var entry = db.AuditLogs.Single(a => a.ActionType == AuditActions.ReservationBlockOverridden);
        Assert.Contains(id.ToString(), entry.Details);
    }

    [Fact]
    public async Task Only_an_admin_can_override()
    {
        Booking();

        var (_, error) = await WalkIn(overrideHold: true, isAdmin: false);

        Assert.Equal("TABLE_RESERVED", error?.Code);
    }

    [Fact]
    public async Task An_order_already_open_is_not_interrupted()
    {
        _clock.Set(SevenPmUtc.AddHours(-3));
        var (order, _) = await WalkIn();
        Booking();
        _clock.Set(SevenPmUtc.AddMinutes(-30));

        using var db = _sqlite.Create();
        var bill = await new BillingCalculator(db).CalculateAsync(order!.OrderID);

        Assert.Equal(0m, bill!.ReservationFee);
        Assert.Null(db.Orders.Single(o => o.OrderID == order.OrderID).CancelledAt);
    }

    [Theory]
    [InlineData("Admin", ReservationStatus.Confirmed, true)]
    [InlineData("Cashier", ReservationStatus.Confirmed, true)]
    [InlineData("Waiter", ReservationStatus.Confirmed, false)]
    [InlineData("Waiter", ReservationStatus.CheckedIn, true)]
    [InlineData("Kitchen Staff", ReservationStatus.CheckedIn, false)]
    public async Task The_customer_name_depends_on_role_and_check_in(
        string role, ReservationStatus status, bool visible)
    {
        Booking(status);
        _clock.Set(SevenPmUtc.AddMinutes(-10));

        var hold = await TableHold(role: role);

        Assert.Equal(visible ? "Test Customer" : null, hold!.CustomerName);
    }

    // ---------------- money ----------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Orders_without_a_reservation_total_the_same_whatever_the_fee_setting(bool takeaway)
    {
        async Task<OrderBillTotals> Total(decimal feeSetting)
        {
            SetFee(feeSetting);
            using var db = _sqlite.Create();
            var builder = Seed.Order().WithTax("VAT", 10m).Item(100m).Item(250m);
            var orderId = (takeaway ? builder : builder.DineIn()).Build(db).OrderID;
            return await BillOf(orderId);
        }

        var off = await Total(0m);
        var on = await Total(500m);

        Assert.Equal((350m, 35m, 0m, 385m), (off.Subtotal, off.TaxAmount, off.ReservationFee, off.GrandTotal));
        Assert.Equal((off.Subtotal, off.TaxAmount, off.ReservationFee, off.GrandTotal),
            (on.Subtotal, on.TaxAmount, on.ReservationFee, on.GrandTotal));
    }

    // ---------------- money through the real payment service ----------------

    private async Task Pay(int orderId, decimal amount, bool partial = false)
    {
        using var db = _sqlite.Create();
        var payments = PrintingKit.Payments(db);
        var (_, error, _) = partial
            ? await payments.ProcessPartialPaymentAsync(orderId,
                new ProcessPartialPaymentDto { Amount = amount, PaymentMethod = "Card" }, 1, "Admin")
            : await payments.ProcessPaymentAsync(orderId,
                new ProcessPaymentDto { Amount = amount, PaymentMethod = "Card" }, 1, "Admin");
        Assert.Null(error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paying_an_order_without_a_reservation_is_the_same_whatever_the_fee_setting(bool takeaway)
    {
        async Task<object> PayWith(decimal feeSetting)
        {
            SetFee(feeSetting);
            int orderId;
            using (var db = _sqlite.Create())
            {
                var builder = Seed.Order().WithTax("VAT", 10m).Item(100m).Item(250m);
                var built = (takeaway ? builder : builder.DineIn()).Build(db);
                // Its own number: the test number service restarts at 1 on every call.
                built.InvoiceNumber = $"INV-FEE-{feeSetting:0}";
                db.SaveChanges();
                orderId = built.OrderID;
            }
            await Pay(orderId, 385m);

            using var check = _sqlite.Create();
            var order = check.Orders.Single(o => o.OrderID == orderId);
            var payment = check.Payments.Single(p => p.OrderID == orderId);
            Assert.NotNull(order.PaidAt);
            return (payment.Amount, payment.TaxAmount, payment.DiscountAmount, payment.ReservationFee,
                order.TotalAmount, order.Subtotal, order.TaxAmount, order.ReservationFee);
        }

        var expected = (385m, 35m, 0m, 0m, 385m, (decimal?)350m, (decimal?)35m, (decimal?)0m);
        Assert.Equal((object)expected, await PayWith(0m));
        Assert.Equal((object)expected, await PayWith(500m));
    }

    [Fact]
    public async Task A_split_payment_records_the_fee_once()
    {
        var id = Booking(ReservationStatus.CheckedIn, fee: 500m);
        int orderId;
        using (var db = _sqlite.Create())
            orderId = Seed.Order().DineIn().WithTax("VAT", 10m).Item(100m).ForReservation(id).Build(db).OrderID;

        // 100 + 10 tax + 500 fee.
        await Pay(orderId, 300m, partial: true);
        await Pay(orderId, 310m, partial: true);

        using var check = _sqlite.Create();
        var payments = check.Payments.Where(p => p.OrderID == orderId).OrderBy(p => p.PaymentID).ToList();
        Assert.Equal(new[] { 0m, 500m }, payments.Select(p => p.ReservationFee));
        var order = check.Orders.Single(o => o.OrderID == orderId);
        Assert.Equal(610m, order.TotalAmount);
        Assert.Equal(500m, order.ReservationFee);
        Assert.Equal(ReservationStatus.Completed, check.Reservations.Single(r => r.ReservationID == id).Status);
    }

    [Fact]
    public async Task A_new_booking_takes_the_fee_from_settings_and_keeps_it()
    {
        SetFee(500m);
        using var db = _sqlite.Create();
        var customer = new Customer { Name = "Guest", Phone = "0770000001" };
        db.Customers.Add(customer);
        db.SaveChanges();

        var (reservation, error) = await Reservations(db).CreateReservationAsync(new CreateReservationDto
        {
            ExistingCustomerID = customer.CustomerID, TableID = 1, ReservationDate = Day, ReservationTime = SevenPm
        }, 1);
        SetFee(900m);

        Assert.Null(error);
        using var after = _sqlite.Create();
        Assert.Equal(500m, after.Reservations.Single(r => r.ReservationID == reservation!.ReservationID).ReservationFee);
    }

    [Fact]
    public async Task The_fee_is_billed_once_and_a_second_call_returns_the_same_order()
    {
        var id = Booking(ReservationStatus.CheckedIn, fee: 500m);

        var first = await FromBooking(id);
        var second = await FromBooking(id);

        Assert.True(first.created);
        Assert.False(second.created);
        Assert.Equal(first.order!.OrderID, second.order!.OrderID);
        Assert.Equal(500m, (await BillOf(first.order.OrderID)).ReservationFee);
        using var db = _sqlite.Create();
        Assert.Equal(1, db.Orders.Count(o => o.ReservationID == id));
        Assert.Equal(db.Reservations.Single(r => r.ReservationID == id).CustomerID,
            db.Orders.Single(o => o.OrderID == first.order.OrderID).CustomerID);
    }

    [Fact]
    public async Task After_cancelling_the_order_a_new_one_carries_the_fee_and_the_old_one_is_never_paid()
    {
        var id = Booking(ReservationStatus.CheckedIn, fee: 500m);
        var first = (await FromBooking(id)).order!;
        using (var db = _sqlite.Create())
            Assert.Null((await Orders(db).CancelOrderAsync(first.OrderID, new CancelOrderDto(), 1)).error);

        var second = await FromBooking(id);

        Assert.True(second.created);
        Assert.NotEqual(first.OrderID, second.order!.OrderID);
        Assert.Equal(500m, (await BillOf(second.order.OrderID)).ReservationFee);
    }

    [Fact]
    public async Task The_database_refuses_a_second_live_order_for_one_reservation()
    {
        var id = Booking(ReservationStatus.CheckedIn, fee: 500m);
        await FromBooking(id);

        using var db = _sqlite.Create();
        await Assert.ThrowsAsync<DbUpdateException>(async () =>
        {
            Seed.Order().DineIn().ForReservation(id).Build(db);
            await db.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task A_paid_reservation_order_cannot_be_opened_again()
    {
        var id = Booking(ReservationStatus.CheckedIn);
        var order = (await FromBooking(id)).order!;
        using (var db = _sqlite.Create())
        {
            db.Orders.Single(o => o.OrderID == order.OrderID).PaidAt = _clock.UtcNow;
            db.Reservations.Single(r => r.ReservationID == id).Status = ReservationStatus.Completed;
            db.SaveChanges();
        }

        var (_, _, error) = await FromBooking(id);

        Assert.Equal("RESERVATION_ORDER_PAID", error?.Code);
    }

    // ---------------- reservation to order ----------------

    [Fact]
    public async Task A_booking_that_is_not_checked_in_gets_no_order()
    {
        var id = Booking();

        var (_, _, error) = await FromBooking(id);

        Assert.Equal("RESERVATION_NOT_CHECKED_IN", error?.Code);
    }

    [Fact]
    public async Task A_reservation_order_is_refused_while_another_order_is_open_on_the_table()
    {
        _clock.Set(SevenPmUtc.AddHours(-3));
        await WalkIn();
        var id = Booking(ReservationStatus.CheckedIn);

        var (_, _, error) = await FromBooking(id);

        Assert.Equal("TABLE_HAS_OPEN_ORDER", error?.Code);
    }

    // ---------------- check-in, cancel, auto-close ----------------

    [Theory]
    [InlineData(-121, "RESERVATION_CHECKIN_TOO_EARLY")]
    [InlineData(-120, null)]
    [InlineData(119, null)]
    [InlineData(120, "RESERVATION_CHECKIN_EXPIRED")]
    public async Task Check_in_is_limited_to_two_hours_either_side(int minutesFromBooking, string? code)
    {
        var id = Booking();
        _clock.Set(SevenPmUtc.AddMinutes(minutesFromBooking));

        using var db = _sqlite.Create();
        var (_, error) = await Reservations(db).CheckInAsync(id);

        Assert.Equal(code, error?.Code);
        Assert.Equal(code == null ? ReservationStatus.CheckedIn : ReservationStatus.Confirmed, StatusOf(id));
    }

    [Fact]
    public async Task Check_in_is_refused_while_the_table_has_an_open_order()
    {
        _clock.Set(SevenPmUtc.AddHours(-3));
        await WalkIn();
        var id = Booking();
        _clock.Set(SevenPmUtc);

        using var db = _sqlite.Create();
        var (_, error) = await Reservations(db).CheckInAsync(id);

        Assert.Equal("TABLE_HAS_OPEN_ORDER", error?.Code);
    }

    [Fact]
    public async Task Guests_who_leave_without_ordering_can_be_cancelled_and_the_table_is_freed()
    {
        var id = Booking();
        using (var db = _sqlite.Create()) await Reservations(db).CheckInAsync(id);

        using var db2 = _sqlite.Create();
        var (success, _) = await Reservations(db2).CancelAsync(id);

        Assert.True(success);
        Assert.Equal(TableStatus.Available, TableStatusOf());
    }

    [Fact]
    public async Task A_checked_in_booking_with_an_order_cannot_be_cancelled()
    {
        var id = Booking(ReservationStatus.CheckedIn);
        await FromBooking(id);

        using var db = _sqlite.Create();
        var (_, error) = await Reservations(db).CancelAsync(id);

        Assert.Equal("INVALID_RESERVATION_STATUS", error?.Code);
    }

    [Fact]
    public async Task A_booking_nobody_arrived_for_is_closed_two_hours_after_its_time()
    {
        var due = Booking();
        var later = Booking(tableId: 2, time: new TimeOnly(20, 0));
        var seated = Booking(ReservationStatus.CheckedIn, tableId: 3);
        var old = Booking(tableId: 2, date: Day.AddDays(-5));

        _clock.Set(SevenPmUtc.AddMinutes(119));
        using (var db = _sqlite.Create()) Assert.Equal(0, await Reservations(db).CloseExpiredAsync());

        _clock.Set(SevenPmUtc.AddMinutes(120));
        using (var db = _sqlite.Create()) Assert.Equal(1, await Reservations(db).CloseExpiredAsync());

        Assert.Equal(ReservationStatus.NoShow, StatusOf(due));
        Assert.Equal(ReservationStatus.Confirmed, StatusOf(later));
        Assert.Equal(ReservationStatus.CheckedIn, StatusOf(seated));
        Assert.Equal(ReservationStatus.Confirmed, StatusOf(old));
    }

    // ---------------- setting ----------------

    [Theory]
    [InlineData("-1")]
    [InlineData("10.005")]
    [InlineData("100000000")]
    public async Task An_invalid_fee_is_rejected(string fee)
    {
        using var db = _sqlite.Create();
        var (_, error) = await new SettingsService(db, Audit(db))
            .UpdateAsync(Settings(decimal.Parse(fee, System.Globalization.CultureInfo.InvariantCulture)), 1);

        Assert.Equal("RESERVATION_FEE_INVALID", error?.Code);
    }

    [Fact]
    public async Task Saving_settings_without_the_fee_keeps_it()
    {
        SetFee(500m);
        using var db = _sqlite.Create();

        var (settings, error) = await new SettingsService(db, Audit(db)).UpdateAsync(Settings(null), 1);

        Assert.Null(error);
        Assert.Equal(500m, settings!.ReservationFee);
    }

    private static UpdateSettingsDto Settings(decimal? fee) => new()
    {
        KitchenMode = "Display", RestaurantName = "Test", ReceiptFormat = "Thermal80mm",
        KotFormat = "Thermal80mm", ReservationFee = fee
    };
}
