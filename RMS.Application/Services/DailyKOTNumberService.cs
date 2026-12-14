using Microsoft.EntityFrameworkCore;
using RMS.Application.Interfaces;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class DailyKOTNumberService : IDailyKOTNumberService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;

    public DailyKOTNumberService(RMSDbContext db, IBusinessClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<(int dailyKOTNumber, DateOnly businessDate)> GetNextAsync(
        string station)
    {
        var businessDate = _clock.CurrentBusinessDate();

        // One atomic UPDATE ... OUTPUT per (date, station): two concurrent Send-to-Kitchen
        // calls cannot receive the same number. It runs inside the caller's transaction when
        // one is open (the caller owns commit/rollback); otherwise it auto-commits.
        var number = await AtomicCounter.NextAsync(
            async () => (await _db.Database
                .SqlQuery<int>($"UPDATE DailyKOTCounters SET LastNumber = LastNumber + 1 OUTPUT INSERTED.LastNumber AS Value WHERE BusinessDate = {businessDate} AND Station = {station}")
                .ToListAsync()).Cast<int?>().FirstOrDefault(),
            () => _db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO DailyKOTCounters (BusinessDate, Station, LastNumber) VALUES ({businessDate}, {station}, 1)"));

        return (number, businessDate);
    }
}
