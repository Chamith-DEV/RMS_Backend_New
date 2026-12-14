namespace RMS.Domain.DEntities;

// Station-specific daily counter — one row per (BusinessDate + Station).
// Kitchen and Bar maintain independent sequences so each station's
// screen shows a clean uninterrupted sequence reflecting only their
// own workload, not interrupted by the other station's tickets.
public class DailyKOTCounter
{
    public DateOnly BusinessDate { get; set; } // composite PK part 1
    public string Station { get; set; } = string.Empty; // composite PK part 2
    public int LastNumber { get; set; }
}