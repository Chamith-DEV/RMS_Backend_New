using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

// Working time. Clock in and clock out use the server's clock; only an Admin may give a time,
// as restaurant wall-clock time. Everything is stored in UTC.
public class WorkSessionService : IWorkSessionService
{
    // A session longer than this is flagged for attention. Nothing is closed automatically.
    public static readonly TimeSpan LongAfter = TimeSpan.FromHours(16);

    public const int RecentDays = 14;
    public const int MaxRangeDays = 366;

    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;
    private readonly IAuditService _audit;

    public WorkSessionService(RMSDbContext db, IBusinessClock clock, IAuditService audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    private static ErrorDto Err(string code, string message) => new() { Code = code, Message = message };

    private static ErrorDto AlreadyClockedIn() => Err("ALREADY_CLOCKED_IN", "You are already clocked in.");

    public async Task<(WorkSessionDto? session, ErrorDto? error)> ClockInAsync(int staffID)
    {
        if (await _db.WorkSessions.AnyAsync(w => w.StaffID == staffID && w.ClockOutAt == null))
            return (null, AlreadyClockedIn());

        var session = new WorkSession { StaffID = staffID, ClockInAt = _clock.UtcNow };
        _db.WorkSessions.Add(session);

        // The audit row needs the new id: save, record, save again, in one transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            // Two requests raced past the check above; the filtered unique index stopped the second.
            _db.Entry(session).State = EntityState.Detached;
            return (null, AlreadyClockedIn());
        }

        _audit.Record(Entry(AuditActions.WorkClockIn, session.WorkSessionID,
            $"Clocked in at {Local(session.ClockInAt)}",
            ("clockIn", Local(session.ClockInAt))));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await LoadAsync(session.WorkSessionID), null);
    }

    public async Task<(WorkSessionDto? session, ErrorDto? error)> ClockOutAsync(int staffID)
    {
        // Lock the open row first: a second clock out waits here and then finds nothing open.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.Database
            .SqlQuery<int>($"SELECT WorkSessionID AS Value FROM WorkSessions WITH (UPDLOCK, ROWLOCK) WHERE StaffID = {staffID} AND ClockOutAt IS NULL")
            .ToListAsync();
        _db.ChangeTracker.Clear();

        var session = await _db.WorkSessions
            .FirstOrDefaultAsync(w => w.StaffID == staffID && w.ClockOutAt == null);
        if (session == null)
            return (null, Err("NOT_CLOCKED_IN", "You are not clocked in."));

        var now = _clock.UtcNow;
        session.ClockOutAt = now;
        session.ClosedByStaffID = staffID;

        _audit.Record(Entry(AuditActions.WorkClockOut, session.WorkSessionID,
            $"Clocked out at {Local(now)} after {Duration(now - session.ClockInAt)}",
            ("clockIn", Local(session.ClockInAt)), ("clockOut", Local(now))));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await LoadAsync(session.WorkSessionID), null);
    }

    public Task<(WorkSessionDto? session, ErrorDto? error)> AdminCloseAsync(
        int workSessionID, AdminClockOutDto dto, int adminStaffID) =>
        AdminSetClockOutAsync(workSessionID, dto, adminStaffID, closing: true);

    public Task<(WorkSessionDto? session, ErrorDto? error)> AdminCorrectAsync(
        int workSessionID, AdminClockOutDto dto, int adminStaffID) =>
        AdminSetClockOutAsync(workSessionID, dto, adminStaffID, closing: false);

    private async Task<(WorkSessionDto? session, ErrorDto? error)> AdminSetClockOutAsync(
        int workSessionID, AdminClockOutDto dto, int adminStaffID, bool closing)
    {
        var note = dto.Note?.Trim();
        if (string.IsNullOrEmpty(note))
            return (null, Err("NOTE_REQUIRED", "Enter a note saying why you are changing this session."));
        if (note.Length > WorkSession.NoteMaxLength)
            return (null, Err("NOTE_TOO_LONG", $"The note cannot be longer than {WorkSession.NoteMaxLength} characters."));
        if (dto.ClockOutLocal == null)
            return (null, Err("CLOCK_OUT_TIME_INVALID", "Enter the clock-out date and time."));

        DateTime clockOut;
        try
        {
            clockOut = _clock.LocalToUtc(dto.ClockOutLocal.Value);
        }
        catch (ArgumentException)
        {
            return (null, Err("CLOCK_OUT_TIME_INVALID", "That is not a valid date and time."));
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.Database
            .SqlQuery<int>($"SELECT WorkSessionID AS Value FROM WorkSessions WITH (UPDLOCK, ROWLOCK) WHERE WorkSessionID = {workSessionID}")
            .ToListAsync();
        _db.ChangeTracker.Clear();

        var session = await _db.WorkSessions.Include(w => w.Staff)
            .FirstOrDefaultAsync(w => w.WorkSessionID == workSessionID);
        if (session == null)
            return (null, Err("WORK_SESSION_NOT_FOUND", "Work session not found."));
        if (closing && session.ClockOutAt != null)
            return (null, Err("WORK_SESSION_ALREADY_CLOSED", "This session is already closed."));
        if (!closing && session.ClockOutAt == null)
            return (null, Err("WORK_SESSION_STILL_OPEN", "This session is still running. Close it instead."));

        if (clockOut <= session.ClockInAt)
            return (null, Err("CLOCK_OUT_TIME_INVALID",
                $"The clock-out time must be after the clock-in time ({Local(session.ClockInAt)})."));
        if (clockOut > _clock.UtcNow)
            return (null, Err("CLOCK_OUT_TIME_INVALID", "The clock-out time cannot be in the future."));

        var nextClockIn = await _db.WorkSessions
            .Where(w => w.StaffID == session.StaffID && w.WorkSessionID != workSessionID
                        && w.ClockInAt > session.ClockInAt)
            .OrderBy(w => w.ClockInAt)
            .Select(w => (DateTime?)w.ClockInAt)
            .FirstOrDefaultAsync();
        if (nextClockIn != null && clockOut > nextClockIn)
            return (null, Err("CLOCK_OUT_TIME_INVALID",
                $"The next session starts at {Local(nextClockIn.Value)}. The clock-out time cannot be later."));

        var oldClockOut = session.ClockOutAt == null ? null : Local(session.ClockOutAt.Value);
        var newClockOut = Local(clockOut);

        session.ClockOutAt = clockOut;
        if (closing) session.ClosedByStaffID = adminStaffID;
        session.AdminChangedByStaffID = adminStaffID;
        session.AdminChangedAt = _clock.UtcNow;
        session.Note = note;

        // The actor (who did it) comes from the signed-in Admin.
        _audit.Record(Entry(
            closing ? AuditActions.WorkAdminClosed : AuditActions.WorkAdminCorrected,
            workSessionID,
            $"{(closing ? "Closed" : "Corrected")} the session of {session.Staff.Name}: clock-out " +
            $"{oldClockOut ?? "(none)"} to {newClockOut}. Note: {note}",
            ("staffName", session.Staff.Name), ("ownerStaffId", session.StaffID),
            ("clockIn", Local(session.ClockInAt)), ("oldClockOut", oldClockOut),
            ("newClockOut", newClockOut), ("note", note)));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return (await LoadAsync(workSessionID), null);
    }

    public async Task<MyWorkDto> GetMineAsync(int staffID)
    {
        var today = _clock.CurrentBusinessDate();
        var weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));   // Monday
        var (weekFromUtc, weekToUtc) = _clock.ToUtcRange(weekStart, weekStart.AddDays(6));
        var (recentFromUtc, _) = _clock.ToUtcRange(today.AddDays(-(RecentDays - 1)), today);

        // The recent window always covers the current week.
        var rows = await Query()
            .Where(w => w.StaffID == staffID && (w.ClockInAt >= recentFromUtc || w.ClockOutAt == null))
            .OrderByDescending(w => w.ClockInAt)
            .ToListAsync();

        var current = rows.FirstOrDefault(w => w.ClockOutAt == null);

        return new MyWorkDto
        {
            Current = current == null ? null : Map(current),
            Recent = rows.Select(Map).ToList(),
            WeekStart = weekStart,
            WeekMinutes = rows
                .Where(w => w.ClockInAt >= weekFromUtc && w.ClockInAt < weekToUtc && w.ClockOutAt != null)
                .Sum(w => WholeMinutes(w.ClockOutAt!.Value - w.ClockInAt))
        };
    }

    public async Task<List<WorkSessionDto>> GetOpenAsync()
    {
        var rows = await Query()
            .Where(w => w.ClockOutAt == null)
            .OrderBy(w => w.ClockInAt)
            .ToListAsync();

        return rows.Select(Map).ToList();
    }

    public async Task<(WorkReportDto? report, ErrorDto? error)> GetReportAsync(
        DateOnly? startDate, DateOnly? endDate, int? staffID)
    {
        // The same codes as the reports.
        if (startDate == null || endDate == null || startDate > endDate)
            return (null, Err("INVALID_DATE_RANGE",
                "Choose a start date and an end date, in that order."));
        if (endDate.Value.DayNumber - startDate.Value.DayNumber + 1 > MaxRangeDays)
            return (null, Err("DATE_RANGE_TOO_LARGE",
                $"The date range cannot be longer than {MaxRangeDays} days."));

        var (fromUtc, toUtc) = _clock.ToUtcRange(startDate.Value, endDate.Value);

        var query = Query().Where(w => w.ClockInAt >= fromUtc && w.ClockInAt < toUtc);
        if (staffID != null) query = query.Where(w => w.StaffID == staffID);

        var sessions = (await query.OrderByDescending(w => w.ClockInAt).ToListAsync())
            .Select(Map)
            .ToList();

        var totals = sessions
            .GroupBy(s => s.StaffID)
            .Select(g => new WorkTotalDto
            {
                StaffID = g.Key,
                StaffName = g.First().StaffName,
                RoleName = g.First().RoleName,
                Minutes = g.Sum(s => s.Minutes ?? 0),
                Sessions = g.Count(s => s.Minutes != null),
                InProgress = g.Any(s => s.ClockOutAt == null),
                LongSessions = g.Count(s => s.IsLong)
            })
            .OrderBy(t => t.StaffName)
            .ToList();

        return (new WorkReportDto { Sessions = sessions, Totals = totals }, null);
    }

    private IQueryable<WorkSession> Query() => _db.WorkSessions.AsNoTracking()
        .Include(w => w.Staff).ThenInclude(s => s.Role)
        .Include(w => w.AdminChangedByStaff);

    private async Task<WorkSessionDto> LoadAsync(int workSessionID) =>
        Map(await Query().FirstAsync(w => w.WorkSessionID == workSessionID));

    private WorkSessionDto Map(WorkSession w) => new()
    {
        WorkSessionID = w.WorkSessionID,
        StaffID = w.StaffID,
        StaffName = w.Staff.Name,
        RoleName = w.Staff.Role.RoleName,
        ClockInAt = w.ClockInAt,
        ClockOutAt = w.ClockOutAt,
        Date = _clock.ToBusinessDate(w.ClockInAt),
        Minutes = w.ClockOutAt == null ? null : WholeMinutes(w.ClockOutAt.Value - w.ClockInAt),
        IsLong = (w.ClockOutAt ?? _clock.UtcNow) - w.ClockInAt > LongAfter,
        ChangedByAdmin = w.AdminChangedByStaffID != null,
        AdminChangedByName = w.AdminChangedByStaff?.Name,
        AdminChangedAt = w.AdminChangedAt,
        Note = w.Note
    };

    private static int WholeMinutes(TimeSpan span) => (int)span.TotalMinutes;

    private static string Duration(TimeSpan span) =>
        $"{(int)span.TotalHours}h {span.Minutes}m";

    // Restaurant time, for audit text and messages.
    private string Local(DateTime utc) =>
        _clock.ToLocal(utc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static AuditEntry Entry(string action, int id, string summary,
        params (string key, object? value)[] details) =>
        new(action, "WorkSession", id, summary) { Details = AuditEntry.D(details) };
}
