namespace RMS.Application.Interfaces;

public interface IDailyOrderNumberService
{
    // Returns the next sequential DailyOrderNumber for today's
    // business date, atomically and safely under concurrent load.
    Task<(int dailyOrderNumber, DateOnly businessDate)> GetNextAsync();
}