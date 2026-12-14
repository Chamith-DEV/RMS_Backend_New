using System.Collections.Concurrent;
using RMS.Application.Interfaces;

namespace RMS.Application.Services;

// Singleton. One API process only: a second instance would not see the other's payments.
public sealed class CashTenderMemory : ICashTenderMemory
{
    // As long as a print job is kept, so that a Retry still finds the amounts.
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);
    public const int MaxEntries = 5000;

    private readonly ConcurrentDictionary<int, (CashTender Tender, DateTimeOffset Expires)> _tenders = new();
    private readonly ConcurrentDictionary<int, DateTimeOffset> _jobs = new();
    private readonly TimeProvider _time;

    public CashTenderMemory(TimeProvider time) => _time = time;

    public void Remember(int paymentId, decimal cashReceived, decimal changeDue)
    {
        var now = _time.GetUtcNow();
        Trim(_tenders, e => e.Expires, now);
        _tenders[paymentId] = (new CashTender(cashReceived, changeDue), now + KeepFor);
    }

    public void Forget(int paymentId) => _tenders.TryRemove(paymentId, out _);

    public CashTender? Find(int paymentId) =>
        _tenders.TryGetValue(paymentId, out var e) && e.Expires > _time.GetUtcNow() ? e.Tender : null;

    public void IncludeInJob(int printJobId)
    {
        var now = _time.GetUtcNow();
        Trim(_jobs, e => e, now);
        _jobs[printJobId] = now + KeepFor;
    }

    public bool IsIncludedInJob(int printJobId) =>
        _jobs.TryGetValue(printJobId, out var expires) && expires > _time.GetUtcNow();

    // Drops expired entries, and the oldest ones when the cap is reached.
    private static void Trim<T>(ConcurrentDictionary<int, T> map, Func<T, DateTimeOffset> expires, DateTimeOffset now)
    {
        foreach (var pair in map)
            if (expires(pair.Value) <= now) map.TryRemove(pair.Key, out _);

        if (map.Count < MaxEntries) return;
        foreach (var key in map.OrderBy(p => expires(p.Value)).Take(map.Count - MaxEntries + 1).Select(p => p.Key).ToList())
            map.TryRemove(key, out _);
    }
}
