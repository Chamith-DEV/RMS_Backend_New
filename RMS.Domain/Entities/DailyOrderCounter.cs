namespace RMS.Domain.DEntities;

// One row per business date — tracks the last issued DailyOrderNumber
// for that date. Using a dedicated counter table is the only safe way
// to generate sequential numbers under concurrent multi-terminal load.
// MAX(DailyOrderNumber) + 1 produces duplicates when two terminals
// hit the database simultaneously; atomic increment on this row does not.
public class DailyOrderCounter
{
    public DateOnly BusinessDate { get; set; }  // PK
    public int LastNumber { get; set; }         // atomically incremented
}