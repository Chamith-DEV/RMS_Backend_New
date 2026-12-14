using Microsoft.EntityFrameworkCore;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

// The one place for the "is this table held for a booking?" rules.
//
// ReservationDate and ReservationTime are restaurant wall-clock values (Asia/Colombo), not UTC.
// They are converted to a UTC instant here and compared with the current UTC time.
public static class ReservationWindow
{
    // A table is held for walk-ins from this long before the booking time...
    public static readonly TimeSpan BlockBefore = TimeSpan.FromMinutes(60);
    // ...until this long after it. Then new orders are allowed and the booking shows as overdue.
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(15);
    // A booking still Confirmed this long after its time is closed as a no-show.
    public static readonly TimeSpan AutoCloseAfter = TimeSpan.FromHours(2);
    // Check-in opens this long before the booking time and ends at AutoCloseAfter.
    public static readonly TimeSpan CheckInBefore = TimeSpan.FromHours(2);

    public const string Upcoming = "Upcoming";
    public const string Due = "Due";
    public const string Overdue = "Overdue";
    public const string CheckedIn = "CheckedIn";

    public sealed record Hold(
        int ReservationID, int TableID, DateOnly Date, TimeOnly Time, string State, string CustomerName)
    {
        public bool Blocks => State != Overdue;
    }

    public static DateTime StartUtc(IBusinessClock clock, DateOnly date, TimeOnly time) =>
        clock.LocalToUtc(date.ToDateTime(time));

    // What a booking means for its table right now; null when it means nothing.
    // A CheckedIn booking only counts while it has no order (the caller filters that).
    public static string? StateOf(ReservationStatus status, DateTime startUtc, DateTime nowUtc)
    {
        var since = nowUtc - startUtc;
        if (since >= AutoCloseAfter) return null;

        if (status == ReservationStatus.CheckedIn)
            return since >= -CheckInBefore ? CheckedIn : null;

        if (status != ReservationStatus.Confirmed || since < -BlockBefore) return null;
        if (since < TimeSpan.Zero) return Upcoming;
        return since <= Grace ? Due : Overdue;
    }

    // The booking that matters for each table: a waiting checked-in guest first, then the next
    // booking that holds the table, then the latest overdue one.
    public static async Task<Dictionary<int, Hold>> LoadByTableAsync(
        RMSDbContext db, IBusinessClock clock, int? tableId = null)
    {
        var now = clock.UtcNow;
        // Calendar date, not business date. A day either side covers windows across midnight.
        var today = DateOnly.FromDateTime(clock.ToLocal(now));
        var from = today.AddDays(-1);
        var to = today.AddDays(1);

        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.ReservationDate >= from && r.ReservationDate <= to
                && (tableId == null || r.TableID == tableId)
                && (r.Status == ReservationStatus.Confirmed
                    || (r.Status == ReservationStatus.CheckedIn
                        && !db.Orders.Any(o => o.ReservationID == r.ReservationID && o.CancelledAt == null))))
            .Select(r => new
            {
                r.ReservationID, r.TableID, r.ReservationDate, r.ReservationTime, r.Status,
                CustomerName = r.Customer.Name
            })
            .ToListAsync();

        return rows
            .Select(r => new
            {
                Row = r,
                State = StateOf(r.Status, StartUtc(clock, r.ReservationDate, r.ReservationTime), now)
            })
            .Where(x => x.State != null)
            .Select(x => new Hold(x.Row.ReservationID, x.Row.TableID, x.Row.ReservationDate,
                x.Row.ReservationTime, x.State!, x.Row.CustomerName))
            .GroupBy(h => h.TableID)
            .ToDictionary(g => g.Key, g =>
                g.Where(h => h.State == CheckedIn).OrderBy(h => h.Date).ThenBy(h => h.Time).FirstOrDefault()
                ?? g.Where(h => h.Blocks).OrderBy(h => h.Date).ThenBy(h => h.Time).FirstOrDefault()
                ?? g.OrderByDescending(h => h.Date).ThenByDescending(h => h.Time).First());
    }
}
