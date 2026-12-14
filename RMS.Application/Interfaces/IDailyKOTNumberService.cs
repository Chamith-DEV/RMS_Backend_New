namespace RMS.Application.Interfaces;

public interface IDailyKOTNumberService
{
    // Returns the next DailyKOTNumber for the given station on today's
    // business date. Kitchen and Bar maintain independent sequences.
    Task<(int dailyKOTNumber, DateOnly businessDate)> GetNextAsync(string station);
}