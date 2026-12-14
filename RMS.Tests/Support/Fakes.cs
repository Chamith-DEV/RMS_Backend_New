using Microsoft.Extensions.Configuration;
using RMS.Application.Services;

namespace RMS.Tests.Support;

// A TimeProvider whose "now" the test sets and moves.
public sealed class FakeTime : TimeProvider
{
    private DateTimeOffset _now;
    public FakeTime(DateTime utc) => _now = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

public static class TestClock
{
    // The real BusinessClock with explicit settings (never appsettings.json): Colombo, +5:30, no DST.
    public static BusinessClock Colombo(int businessDayStartHour = 0) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Restaurant:TimeZoneId"] = "Asia/Colombo",
            ["Restaurant:BusinessDayStartHour"] = businessDayStartHour.ToString()
        }).Build());

    // A Colombo wall-clock time expressed in UTC (Colombo is UTC+5:30), e.g. 00:00 Colombo = 18:30 UTC the day before.
    public static DateTime ColomboLocalToUtc(int y, int m, int d, int hh = 0, int mm = 0) =>
        new DateTime(y, m, d, hh, mm, 0, DateTimeKind.Utc).AddHours(-5).AddMinutes(-30);
}
