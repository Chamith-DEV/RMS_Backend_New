using Microsoft.EntityFrameworkCore;
using RMS.Application.Interfaces;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class InvoiceNumberService : IInvoiceNumberService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;

    public InvoiceNumberService(RMSDbContext db, IBusinessClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<string> GetNextAsync()
    {
        var year = _clock.CurrentBusinessDate().Year;

        // The increment is a single atomic statement, so it needs no transaction of its own.
        // When the caller (PaymentService) has one open, the statement runs inside it and the
        // counter commits or rolls back together with the payment.
        var number = await AtomicCounter.NextAsync(
            async () => (await _db.Database
                .SqlQuery<int>($"UPDATE InvoiceCounters SET LastNumber = LastNumber + 1 OUTPUT INSERTED.LastNumber AS Value WHERE Year = {year}")
                .ToListAsync()).Cast<int?>().FirstOrDefault(),
            () => _db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO InvoiceCounters (Year, LastNumber) VALUES ({year}, 1)"));

        return $"INV-{year}-{number:D6}";
    }
}
