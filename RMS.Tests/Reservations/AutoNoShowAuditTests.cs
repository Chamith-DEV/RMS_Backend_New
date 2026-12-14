using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Reservations;

// Automatic no-shows appear in the audit log as "System", and every reader copes with no staff member.
public class AutoNoShowAuditTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();
    private readonly BusinessClock _clock = TestClock.Colombo();

    public void Dispose() => _sqlite.Dispose();

    private int Booking(ReservationStatus status, decimal fee = 500m, string phone = "0771112223")
    {
        using var db = _sqlite.Create();
        var customer = new Customer { Name = "Nimal Perera", Phone = phone };
        db.Customers.Add(customer);
        db.SaveChanges();
        var reservation = new Reservation
        {
            CustomerID = customer.CustomerID, TableID = 1, CreatedByStaffID = 2, Status = status,
            ReservationDate = _clock.CurrentBusinessDate().AddDays(-1),
            ReservationTime = new TimeOnly(19, 30), ReservationFee = fee
        };
        db.Reservations.Add(reservation);
        db.SaveChanges();
        return reservation.ReservationID;
    }

    private async Task<int> CloseExpired()
    {
        using var db = _sqlite.Create();
        return await new ReservationService(db, _clock, PrintingKit.Audit(db)).CloseExpiredAsync();
    }

    private async Task<List<AuditLogItemDto>> Log(int? actorId = null, string? actor = null)
    {
        using var db = _sqlite.Create();
        var today = _clock.CurrentBusinessDate();
        var (page, error) = await new AuditLogService(db, _clock).GetAsync(new AuditLogQueryDto
        {
            StartDate = today.AddDays(-1), EndDate = today.AddDays(1),
            ActorId = actorId, Actor = actor, Page = 1, PageSize = 50
        });
        Assert.Null(error);
        return page!.Items;
    }

    [Fact]
    public async Task Each_automatic_no_show_is_audited_once_with_the_booking_details()
    {
        var overdue = Booking(ReservationStatus.Confirmed);
        Booking(ReservationStatus.Cancelled, phone: "0771112224");

        Assert.Equal(1, await CloseExpired());
        Assert.Equal(0, await CloseExpired());

        var row = Assert.Single(await Log());
        Assert.Equal((null, "System", "System"), (row.ActorId, row.ActorUsername, row.ActorRole));
        Assert.Equal((AuditActions.ReservationAutoNoShow, "Reservation", overdue),
            (row.Action, row.EntityType, row.EntityId));
        Assert.Equal("Reservation marked no-show (automatic)", row.ActionLabel);
        Assert.Contains("Nimal Perera", row.Summary);
        Assert.Contains("19:30", row.Summary);
        Assert.Contains("\"fee\":500", row.Details);
        Assert.DoesNotContain("0771112223", row.Summary + row.Details);   // never the phone
        Assert.Null(row.ClientIp);
    }

    [Fact]
    public async Task The_log_and_its_filters_show_a_row_without_a_staff_member_as_System()
    {
        using (var db = _sqlite.Create())
        {
            // One row by a person, one by nobody with no snapshot at all.
            db.AuditLogs.Add(new AuditLog { StaffID = 1, ActorUsername = "admin", ActorRole = "Admin", ActionType = "A", Timestamp = DateTime.UtcNow });
            db.AuditLogs.Add(new AuditLog { StaffID = null, ActionType = "B", Timestamp = DateTime.UtcNow });
            db.SaveChanges();
        }
        Booking(ReservationStatus.Confirmed);
        await CloseExpired();

        Assert.Equal(3, (await Log()).Count);

        var system = await Log(actorId: AuditLogService.SystemActorId);
        Assert.Equal(2, system.Count);
        Assert.All(system, r => Assert.Equal((null, "System", "System"), (r.ActorId, r.ActorUsername, r.ActorRole)));

        var person = Assert.Single(await Log(actorId: 1));
        Assert.Equal("admin", person.ActorUsername);

        Assert.Single(await Log(actor: "Syst"));   // the username filter finds the written snapshot
    }
}
