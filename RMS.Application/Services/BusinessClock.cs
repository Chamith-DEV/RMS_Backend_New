using Microsoft.Extensions.Configuration;
using RMS.Application.Interfaces;

namespace RMS.Application.Services;

public class BusinessClock : IBusinessClock
{
    private readonly TimeZoneInfo _tz;
    private readonly int _businessDayStartHour;

    public BusinessClock(IConfiguration configuration)
    {
        var tzId = configuration["Restaurant:TimeZoneId"] ?? "Asia/Colombo";
        _tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        _businessDayStartHour = int.TryParse(
            configuration["Restaurant:BusinessDayStartHour"], out var h) ? h : 0;
    }

    // Virtual so tests can fix "now".
    public virtual DateTime UtcNow => DateTime.UtcNow;

    public DateTime LocalToUtc(DateTime local)
        => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _tz);

    public DateOnly CurrentBusinessDate()
        => ToBusinessDate(UtcNow);

    public DateTime ToLocal(DateTime utc)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _tz);

    public DateOnly ToBusinessDate(DateTime utc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utc, DateTimeKind.Utc), _tz);
        // Subtract BusinessDayStartHour so that e.g. 01:00 local with
        // startHour=6 still resolves to the previous calendar day.
        return DateOnly.FromDateTime(local.AddHours(-_businessDayStartHour));
    }

    public (DateTime startUtc, DateTime endExclusiveUtc) ToUtcRange(DateOnly start, DateOnly end)
    {
        // The business day for `start` begins at BusinessDayStartHour local.
        var startLocal = start.ToDateTime(TimeOnly.MinValue).AddHours(_businessDayStartHour);
        // The business day for `end` ends at BusinessDayStartHour the NEXT day.
        var endExclusiveLocal = end.ToDateTime(TimeOnly.MinValue)
            .AddDays(1).AddHours(_businessDayStartHour);

        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(startLocal, DateTimeKind.Unspecified), _tz);
        var endExclusiveUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(endExclusiveLocal, DateTimeKind.Unspecified), _tz);

        return (startUtc, endExclusiveUtc);
    }
}
