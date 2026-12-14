using Microsoft.EntityFrameworkCore;
using RMS.Application.Interfaces;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class DailyOrderNumberService : IDailyOrderNumberService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;

    public DailyOrderNumberService(RMSDbContext db, IBusinessClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<(int dailyOrderNumber, DateOnly businessDate)> GetNextAsync()
    {
        var businessDate = _clock.CurrentBusinessDate();

        // One atomic UPDATE ... OUTPUT: no two terminals can receive the same number.
        // It runs inside the caller's transaction when one is open (the caller owns
        // commit/rollback); otherwise it is a single auto-committed statement.
        var number = await AtomicCounter.NextAsync(
            async () => (await _db.Database
                .SqlQuery<int>($"UPDATE DailyOrderCounters SET LastNumber = LastNumber + 1 OUTPUT INSERTED.LastNumber AS Value WHERE BusinessDate = {businessDate}")
                .ToListAsync()).Cast<int?>().FirstOrDefault(),
            () => _db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO DailyOrderCounters (BusinessDate, LastNumber) VALUES ({businessDate}, 1)"));

        return (number, businessDate);
    }
}
