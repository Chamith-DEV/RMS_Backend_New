using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RMS.API.Controllers;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;
using RMS.Tests.Support;

namespace RMS.Tests.WorkTime;

// Clock in / clock out. "Now" is fixed; times are written as Colombo wall-clock (UTC+5:30).
// Seeded staff: 1 Admin, 2 Cashier, 3 Waiter, 4 Kitchen. The audit actor is always staff 1.
public class WorkSessionTests : IDisposable
{
    private const int Admin = 1, Cashier = 2, Waiter = 3, Kitchen = 4;

    private sealed class Clock : BusinessClock
    {
        public Clock() : base(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Restaurant:TimeZoneId"] = "Asia/Colombo",
            ["Restaurant:BusinessDayStartHour"] = "0"
        }).Build())
        { }

        public DateTime Now { get; set; } = At(10, 12, 0);   // Thursday 10 Dec 2026, noon
        public override DateTime UtcNow => Now;
    }

    // A Colombo time in December 2026, as UTC.
    private static DateTime At(int day, int hour, int minute) =>
        TestClock.ColomboLocalToUtc(2026, 12, day, hour, minute);

    private static DateTime Local(int day, int hour, int minute) => new(2026, 12, day, hour, minute, 0);

    private readonly SqliteTestDb _sqlite = new();
    private readonly Clock _clock = new();

    public void Dispose() => _sqlite.Dispose();

    private WorkSessionService Service(RMSDbContext db) => new(db, _clock, PrintingKit.Audit(db));

    private async Task<T> Run<T>(Func<WorkSessionService, Task<T>> action)
    {
        using var db = _sqlite.Create();
        return await action(Service(db));
    }

    private int Session(int staffId, DateTime clockIn, DateTime? clockOut = null)
    {
        using var db = _sqlite.Create();
        var session = new WorkSession
        {
            StaffID = staffId,
            ClockInAt = clockIn,
            ClockOutAt = clockOut,
            ClosedByStaffID = clockOut == null ? null : staffId
        };
        db.WorkSessions.Add(session);
        db.SaveChanges();
        return session.WorkSessionID;
    }

    private WorkSession Row(int id)
    {
        using var db = _sqlite.Create();
        return db.WorkSessions.AsNoTracking().Single(w => w.WorkSessionID == id);
    }

    private List<AuditLog> Audit()
    {
        using var db = _sqlite.Create();
        return db.AuditLogs.AsNoTracking().OrderBy(a => a.AuditLogID).ToList();
    }

    private static AdminClockOutDto Dto(DateTime? local, string? note = "forgot to clock out") =>
        new() { ClockOutLocal = local, Note = note };

    [Fact]
    public async Task Clock_in_and_out_use_the_server_clock_and_are_audited()
    {
        _clock.Now = At(10, 9, 0);
        var (opened, error) = await Run(s => s.ClockInAsync(Waiter));
        Assert.Null(error);
        Assert.Null(opened!.ClockOutAt);
        Assert.Null(opened.Minutes);

        _clock.Now = At(10, 17, 45);
        var (closed, outError) = await Run(s => s.ClockOutAsync(Waiter));

        Assert.Null(outError);
        Assert.Equal(525, closed!.Minutes);
        Assert.False(closed.ChangedByAdmin);
        var row = Row(closed.WorkSessionID);
        Assert.Equal(At(10, 9, 0), row.ClockInAt);
        Assert.Equal(At(10, 17, 45), row.ClockOutAt);
        Assert.Equal(Waiter, row.ClosedByStaffID);
        Assert.Equal(new[] { "WORK_CLOCK_IN", "WORK_CLOCK_OUT" }, Audit().Select(a => a.ActionType));
        Assert.All(Audit(), a => Assert.Equal("WorkTime", a.Module));
    }

    [Fact]
    public async Task Second_clock_in_and_clock_out_without_a_session_are_refused()
    {
        var (_, notIn) = await Run(s => s.ClockOutAsync(Waiter));
        Assert.Equal("NOT_CLOCKED_IN", notIn!.Code);

        await Run(s => s.ClockInAsync(Waiter));
        var (_, twice) = await Run(s => s.ClockInAsync(Waiter));

        Assert.Equal("ALREADY_CLOCKED_IN", twice!.Code);
        Assert.Single(Audit());
    }

    [Theory]
    [InlineData(Admin)]
    [InlineData(Cashier)]
    [InlineData(Kitchen)]
    public async Task Each_person_has_their_own_session(int staffId)
    {
        await Run(s => s.ClockInAsync(Waiter));

        var (session, error) = await Run(s => s.ClockInAsync(staffId));
        Assert.Null(error);
        Assert.Equal(staffId, session!.StaffID);

        await Run(s => s.ClockOutAsync(staffId));
        Assert.NotNull((await Run(s => s.GetMineAsync(Waiter))).Current);   // not touched
    }

    [Fact]
    public void The_database_allows_only_one_open_session_per_person()
    {
        Session(Waiter, At(9, 9, 0), At(9, 17, 0));
        Session(Waiter, At(10, 9, 0));

        Assert.Throws<DbUpdateException>(() => Session(Waiter, At(10, 10, 0)));
        Session(Cashier, At(10, 10, 0));
    }

    [Fact]
    public void Own_endpoints_are_for_every_role_and_the_rest_for_Admin_only()
    {
        var type = typeof(WorkSessionsController);
        var onClass = type.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(onClass);
        Assert.Null(onClass!.Roles);

        string? Roles(string method) => type.GetMethod(method)!.GetCustomAttribute<AuthorizeAttribute>()?.Roles;

        foreach (var own in new[] { "GetMine", "ClockIn", "ClockOut" })
            Assert.Null(Roles(own));
        foreach (var admin in new[] { "GetOpen", "GetReport", "Close", "Correct" })
            Assert.Equal("Admin", Roles(admin));
    }

    [Fact]
    public async Task Admin_close_stores_the_Colombo_time_marks_the_session_and_audits_it()
    {
        var id = Session(Waiter, At(9, 9, 0));

        var (session, error) = await Run(s => s.AdminCloseAsync(id, Dto(Local(9, 17, 30), "  went home  "), Admin));

        Assert.Null(error);
        Assert.True(session!.ChangedByAdmin);
        Assert.Equal("went home", session.Note);
        Assert.Equal(510, session.Minutes);
        var row = Row(id);
        Assert.Equal(new DateTime(2026, 12, 9, 12, 0, 0), row.ClockOutAt);   // 17:30 Colombo
        Assert.Equal(Admin, row.ClosedByStaffID);
        Assert.Equal(Admin, row.AdminChangedByStaffID);
        Assert.Equal(_clock.Now, row.AdminChangedAt);

        var audit = Assert.Single(Audit());
        Assert.Equal("WORK_ADMIN_CLOSED", audit.ActionType);
        Assert.Equal(Admin, audit.StaffID);
        Assert.Contains("\"oldClockOut\":null", audit.Details);
        Assert.Contains("\"newClockOut\":\"2026-12-09 17:30\"", audit.Details);
        Assert.Contains("\"note\":\"went home\"", audit.Details);
        Assert.Contains("\"ownerStaffId\":3", audit.Details);
    }

    [Fact]
    public async Task Correction_keeps_the_old_and_new_time_in_the_audit()
    {
        var id = Session(Waiter, At(9, 9, 0), At(10, 8, 0));

        var (session, error) = await Run(s => s.AdminCorrectAsync(id, Dto(Local(9, 18, 0), "left at six"), Admin));

        Assert.Null(error);
        Assert.True(session!.ChangedByAdmin);
        Assert.False(session.IsLong);
        Assert.Equal(540, session.Minutes);
        Assert.Equal(Waiter, Row(id).ClosedByStaffID);   // who ended it is unchanged

        var audit = Assert.Single(Audit());
        Assert.Equal("WORK_ADMIN_CORRECTED", audit.ActionType);
        Assert.Equal(Admin, audit.StaffID);
        Assert.Contains("\"oldClockOut\":\"2026-12-10 08:00\"", audit.Details);
        Assert.Contains("\"newClockOut\":\"2026-12-09 18:00\"", audit.Details);
        Assert.Contains("left at six", audit.Details);
        Assert.Contains("left at six", audit.Summary);
    }

    // The exact body a datetime-local input produces, read the way the API reads it.
    [Fact]
    public void The_browsers_clock_out_time_is_read_as_restaurant_wall_clock_time()
    {
        var dto = JsonSerializer.Deserialize<AdminClockOutDto>(
            """{"clockOutLocal":"2026-12-10T17:30","note":"x"}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(new DateTime(2026, 12, 10, 17, 30, 0), dto.ClockOutLocal);
        Assert.Equal(DateTimeKind.Unspecified, dto.ClockOutLocal!.Value.Kind);
    }

    [Fact]
    public async Task A_note_of_the_longest_allowed_length_is_recorded_in_full()
    {
        var id = Session(Waiter, At(9, 9, 0));
        var note = new string('n', WorkSession.NoteMaxLength);

        var (_, error) = await Run(s => s.AdminCloseAsync(id, Dto(Local(9, 17, 0), note), Admin));

        Assert.Null(error);
        Assert.Contains($"\"note\":\"{note}\"", Audit().Single().Details);
    }

    // Both Admin actions: clock in is 9 Dec 09:00, now is 10 Dec 12:00.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Admin_times_and_notes_are_validated(bool closing)
    {
        var id = Session(Waiter, At(9, 9, 0), closing ? null : At(9, 17, 0));

        async Task<string?> Code(AdminClockOutDto dto) => (await Run(s =>
            closing ? s.AdminCloseAsync(id, dto, Admin) : s.AdminCorrectAsync(id, dto, Admin))).error?.Code;

        Assert.Equal("NOTE_REQUIRED", await Code(Dto(Local(9, 18, 0), null)));
        Assert.Equal("NOTE_REQUIRED", await Code(Dto(Local(9, 18, 0), "   ")));
        Assert.Equal("NOTE_TOO_LONG", await Code(Dto(Local(9, 18, 0), new string('n', 201))));
        Assert.Equal("CLOCK_OUT_TIME_INVALID", await Code(Dto(null)));
        Assert.Equal("CLOCK_OUT_TIME_INVALID", await Code(Dto(Local(9, 8, 59))));    // before clock in
        Assert.Equal("CLOCK_OUT_TIME_INVALID", await Code(Dto(Local(9, 9, 0))));     // equal to clock in
        Assert.Equal("CLOCK_OUT_TIME_INVALID", await Code(Dto(Local(10, 12, 1))));   // future
        Assert.Empty(Audit());
        Assert.False(Row(id).AdminChangedByStaffID.HasValue);

        Assert.Null(await Code(Dto(Local(10, 12, 0))));                              // exactly now
    }

    [Fact]
    public async Task Close_and_correct_refuse_the_wrong_state_and_unknown_ids()
    {
        var open = Session(Waiter, At(10, 9, 0));
        var done = Session(Cashier, At(9, 9, 0), At(9, 17, 0));

        Assert.Equal("WORK_SESSION_STILL_OPEN",
            (await Run(s => s.AdminCorrectAsync(open, Dto(Local(10, 11, 0)), Admin))).error!.Code);
        Assert.Equal("WORK_SESSION_ALREADY_CLOSED",
            (await Run(s => s.AdminCloseAsync(done, Dto(Local(9, 16, 0)), Admin))).error!.Code);
        Assert.Equal("WORK_SESSION_NOT_FOUND",
            (await Run(s => s.AdminCloseAsync(999, Dto(Local(9, 16, 0)), Admin))).error!.Code);
    }

    [Fact]
    public async Task Correction_cannot_run_into_the_next_session()
    {
        var first = Session(Waiter, At(9, 9, 0), At(9, 13, 0));
        Session(Waiter, At(9, 15, 0), At(9, 20, 0));

        Assert.Equal("CLOCK_OUT_TIME_INVALID",
            (await Run(s => s.AdminCorrectAsync(first, Dto(Local(9, 15, 1)), Admin))).error!.Code);
        Assert.Null((await Run(s => s.AdminCorrectAsync(first, Dto(Local(9, 15, 0)), Admin))).error);
    }

    [Theory]
    [InlineData(16 * 60, false)]
    [InlineData(16 * 60 + 1, true)]
    public async Task Long_sessions_are_flagged_and_never_closed(int minutes, bool isLong)
    {
        var running = Session(Waiter, _clock.Now.AddMinutes(-minutes));
        Session(Cashier, At(8, 6, 0), At(8, 6, 0).AddMinutes(minutes));

        var open = await Run(s => s.GetOpenAsync());
        var finished = (await Run(s => s.GetReportAsync(new(2026, 12, 8), new(2026, 12, 8), null))).report!;

        Assert.Equal(isLong, Assert.Single(open).IsLong);
        Assert.Equal(isLong, Assert.Single(finished.Sessions).IsLong);
        Assert.Equal(isLong ? 1 : 0, finished.Totals.Single().LongSessions);
        Assert.Null(Row(running).ClockOutAt);
    }

    [Fact]
    public async Task A_session_counts_on_the_Colombo_date_of_its_clock_in()
    {
        // 23:30 on the 8th in Colombo is 18:00 UTC; it ends after midnight.
        Session(Waiter, At(8, 23, 30), At(9, 2, 0));
        // 00:30 on the 9th in Colombo is still the 8th in UTC.
        Session(Cashier, At(9, 0, 30), At(9, 1, 30));

        var eighth = (await Run(s => s.GetReportAsync(new(2026, 12, 8), new(2026, 12, 8), null))).report!;
        var ninth = (await Run(s => s.GetReportAsync(new(2026, 12, 9), new(2026, 12, 9), null))).report!;

        var late = Assert.Single(eighth.Sessions);
        Assert.Equal(Waiter, late.StaffID);
        Assert.Equal(new DateOnly(2026, 12, 8), late.Date);
        Assert.Equal(150, late.Minutes);
        Assert.Equal(Cashier, Assert.Single(ninth.Sessions).StaffID);
    }

    [Fact]
    public async Task The_week_starts_Monday_midnight_in_Colombo_and_skips_the_running_session()
    {
        // Monday is 7 Dec. Sunday 23:59 belongs to the week before, Monday 00:00 to this one.
        Session(Waiter, At(6, 23, 59), At(7, 0, 59));
        Session(Waiter, At(7, 0, 0), At(7, 2, 0));
        Session(Waiter, At(9, 9, 0), At(9, 10, 30));
        Session(Waiter, At(10, 9, 0));

        var mine = await Run(s => s.GetMineAsync(Waiter));

        Assert.Equal(new DateOnly(2026, 12, 7), mine.WeekStart);
        Assert.Equal(210, mine.WeekMinutes);
        Assert.Equal(4, mine.Recent.Count);
        Assert.NotNull(mine.Current);
    }

    [Fact]
    public async Task My_history_covers_14_days_and_always_the_open_session()
    {
        var old = Session(Waiter, At(1, 9, 0).AddMonths(-2));
        Session(Waiter, At(1, 9, 0).AddDays(-5), At(1, 17, 0).AddDays(-5));   // 26 Nov: too old
        Session(Cashier, At(9, 9, 0), At(9, 17, 0));

        var mine = await Run(s => s.GetMineAsync(Waiter));

        Assert.Equal(old, Assert.Single(mine.Recent).WorkSessionID);
        Assert.Equal(old, mine.Current!.WorkSessionID);
        Assert.Equal(0, mine.WeekMinutes);
    }

    [Fact]
    public async Task Report_totals_per_person_filter_by_person_and_limit_the_range()
    {
        Session(Waiter, At(8, 9, 0), At(8, 17, 0));
        Session(Waiter, At(9, 9, 0), At(9, 13, 0));
        Session(Waiter, At(10, 9, 0));
        Session(Cashier, At(9, 9, 0), At(9, 10, 0));

        var all = (await Run(s => s.GetReportAsync(new(2026, 12, 8), new(2026, 12, 10), null))).report!;
        var waiter = all.Totals.Single(t => t.StaffID == Waiter);

        Assert.Equal(720, waiter.Minutes);
        Assert.Equal(2, waiter.Sessions);
        Assert.True(waiter.InProgress);
        Assert.Equal(60, all.Totals.Single(t => t.StaffID == Cashier).Minutes);

        var one = (await Run(s => s.GetReportAsync(new(2026, 12, 8), new(2026, 12, 10), Cashier))).report!;
        Assert.Equal(Cashier, Assert.Single(one.Sessions).StaffID);

        async Task<string?> Code(DateOnly? from, DateOnly? to) =>
            (await Run(s => s.GetReportAsync(from, to, null))).error?.Code;

        Assert.Equal("INVALID_DATE_RANGE", await Code(null, new(2026, 12, 8)));
        Assert.Equal("INVALID_DATE_RANGE", await Code(new(2026, 12, 9), new(2026, 12, 8)));
        Assert.Equal("DATE_RANGE_TOO_LARGE", await Code(new(2025, 12, 9), new(2026, 12, 10)));
        Assert.Null(await Code(new(2025, 12, 10), new(2026, 12, 10)));
    }

    [Fact]
    public async Task A_deactivated_persons_open_session_is_listed_and_can_be_closed()
    {
        var id = Session(Waiter, At(9, 9, 0));
        using (var db = _sqlite.Create())
        {
            db.Staff.Single(s => s.StaffID == Waiter).IsActive = false;
            db.SaveChanges();
        }

        Assert.Single(await Run(s => s.GetOpenAsync()));
        Assert.Null((await Run(s => s.AdminCloseAsync(id, Dto(Local(9, 17, 0)), Admin))).error);
        Assert.Empty(await Run(s => s.GetOpenAsync()));
    }
}
