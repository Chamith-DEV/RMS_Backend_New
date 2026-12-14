namespace RMS.Application.Interfaces;

public interface IBusinessClock
{
    DateTime UtcNow { get; }

    // The UTC instant of a restaurant wall-clock time (reservation date + time).
    DateTime LocalToUtc(DateTime local);

    // The current business date in the restaurant's time zone,
    // adjusted for BusinessDayStartHour.
    DateOnly CurrentBusinessDate();

    // The restaurant's wall-clock time for a UTC DateTime (for printed documents).
    DateTime ToLocal(DateTime utc);

    // Converts a UTC DateTime to the business date it belongs to.
    DateOnly ToBusinessDate(DateTime utc);

    // Returns a half-open UTC range [startUtc, endExclusiveUtc) that covers
    // the given local business days, honouring BusinessDayStartHour.
    (DateTime startUtc, DateTime endExclusiveUtc) ToUtcRange(DateOnly start, DateOnly end);
}
