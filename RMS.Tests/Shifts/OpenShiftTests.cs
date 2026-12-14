using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using RMS.API.Controllers;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Shifts;

// The Admin's list of open shifts, and closing a shift only once.
// Seeded staff: 1 Admin, 2 Cashier, 3 Waiter, 4 Kitchen.
public class OpenShiftTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static ShiftService Service(RMS.Infrastructure.Data.RMSDbContext db) =>
        new(db, TestClock.Colombo(), PrintingKit.Audit(db));

    private int Shift(int staffId, decimal openingCash, DateTime openedAt, ShiftStatus status = ShiftStatus.Open)
    {
        using var db = _sqlite.Create();
        var shift = new CashierShift { StaffID = staffId, OpeningCash = openingCash, OpenedAt = openedAt, Status = status };
        db.CashierShifts.Add(shift);
        db.SaveChanges();
        return shift.ShiftID;
    }

    // Cash 1000 and a refunded cash 200 count; card and QR do not. +300 in, -50 out, -200 cash refund,
    // and a card refund that must not touch the drawer.
    private void Activity(int shiftId)
    {
        using var db = _sqlite.Create();
        Payment Pay(decimal amount, PaymentMethod method, PaymentStatus status = PaymentStatus.Completed) => new()
        {
            OrderID = 1, ShiftID = shiftId, ProcessedByStaffID = 2, Amount = amount,
            PaymentMethod = method, PaymentStatus = status, PaymentDate = DateTime.UtcNow
        };
        var cash = Pay(1000m, PaymentMethod.Cash);
        var refunded = Pay(200m, PaymentMethod.Cash, PaymentStatus.Refunded);
        var card = Pay(5000m, PaymentMethod.Card);
        db.Payments.AddRange(cash, refunded, card, Pay(700m, PaymentMethod.QR));
        db.CashMovements.AddRange(
            new CashMovement { ShiftID = shiftId, RecordedByStaffID = 2, Direction = CashMovementDirection.In, Amount = 300m, Reason = "float" },
            new CashMovement { ShiftID = shiftId, RecordedByStaffID = 2, Direction = CashMovementDirection.Out, Amount = 50m, Reason = "ice" });
        db.SaveChanges();
        db.Refunds.AddRange(
            new Refund { PaymentID = refunded.PaymentID, ShiftID = shiftId, Amount = 200m, ApprovedByStaffID = 1, Reason = "x", RefundDate = DateTime.UtcNow },
            new Refund { PaymentID = card.PaymentID, ShiftID = shiftId, Amount = 90m, ApprovedByStaffID = 1, Reason = "x", RefundDate = DateTime.UtcNow });
        db.SaveChanges();
    }

    [Fact]
    public async Task Lists_every_open_shift_however_old_and_no_closed_one()
    {
        var old = Shift(2, 500m, DateTime.UtcNow.AddDays(-40));
        var today = Shift(1, 100m, DateTime.UtcNow);
        Shift(3, 900m, DateTime.UtcNow, ShiftStatus.Closed);

        using var db = _sqlite.Create();
        var open = await Service(db).GetOpenShiftsAsync();

        Assert.Equal(new[] { old, today }, open.Select(s => s.ShiftID));
        Assert.All(open, s => Assert.False(string.IsNullOrEmpty(s.StaffName)));
    }

    [Fact]
    public async Task Expected_so_far_counts_the_drawer_only_and_matches_the_close_preview()
    {
        var shiftId = Shift(2, 500m, DateTime.UtcNow);
        Activity(shiftId);

        using var db = _sqlite.Create();
        var summary = Assert.Single(await Service(db).GetOpenShiftsAsync());
        var (preview, _) = await Service(db).GetClosePreviewAsync(shiftId, 0m, 1, "Admin");

        // 500 + (1000 + 200) + 300 - 50 - 200
        Assert.Equal(1750m, summary.ExpectedCashSoFar);
        Assert.Equal((1200m, 300m, 50m, 200m),
            (summary.TotalCashSales, summary.TotalCashIn, summary.TotalCashOut, summary.TotalCashRefunds));
        Assert.Equal(preview!.ExpectedCash, summary.ExpectedCashSoFar);
    }

    [Fact]
    public async Task A_second_close_is_refused_and_keeps_the_first_count()
    {
        var shiftId = Shift(2, 500m, DateTime.UtcNow);
        using (var db = _sqlite.Create())
            Assert.Null((await Service(db).CloseShiftAsync(shiftId, new CloseShiftDto { ClosingCash = 500m }, 2, "Cashier")).error);

        using (var db = _sqlite.Create())
        {
            var (_, error) = await Service(db).CloseShiftAsync(
                shiftId, new CloseShiftDto { ClosingCash = 999m, DifferenceReason = "late" }, 1, "Admin");
            Assert.Equal("SHIFT_ALREADY_CLOSED", error!.Code);
        }

        using var check = _sqlite.Create();
        var shift = check.CashierShifts.Single();
        Assert.Equal((500m, 2), (shift.ClosingCash!.Value, shift.ClosedByStaffID!.Value));
    }

    [Fact]
    public async Task A_cashier_cannot_close_another_persons_shift()
    {
        var shiftId = Shift(1, 500m, DateTime.UtcNow);

        using var db = _sqlite.Create();
        var (_, error) = await Service(db).CloseShiftAsync(shiftId, new CloseShiftDto { ClosingCash = 500m }, 2, "Cashier");

        Assert.Equal("NOT_SHIFT_OWNER", error!.Code);
    }

    [Fact]
    public void The_open_shifts_endpoint_is_for_admins_only()
    {
        var method = typeof(ShiftsController).GetMethod(nameof(ShiftsController.GetOpenShifts))!;

        Assert.Equal("Admin", method.GetCustomAttribute<AuthorizeAttribute>()!.Roles);
    }
}
