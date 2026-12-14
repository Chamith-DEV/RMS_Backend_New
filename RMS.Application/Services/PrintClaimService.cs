using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.Application.Services;

// Registered as a singleton. Held in memory on purpose (no schema change): restarting the API
// forgets the claims. Each browser also remembers what it printed itself.
public class PrintClaimService : IPrintClaimService
{
    // A claim not completed after this long is "Unconfirmed": the tab was probably closed or
    // refreshed mid-print. It is never auto-printed again; a person may take it over.
    public static readonly TimeSpan UnconfirmedAfter = TimeSpan.FromSeconds(60);

    // Well past the 2 hours the Print Station looks back.
    public static readonly TimeSpan KeepFor = TimeSpan.FromHours(12);

    private sealed record Entry(string Token, DateTimeOffset At, bool Printed);

    private readonly Dictionary<(int KotId, PrintClaimKind Kind, int ItemId), Entry> _claims = new();
    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly DateTime _startedAtUtc;

    public PrintClaimService(TimeProvider time)
    {
        _time = time;
        _startedAtUtc = time.GetUtcNow().UtcDateTime;
    }

    public (string? token, ErrorDto? error) Claim(int kotId, PrintClaimKind kind, DateTime sentAtUtc, bool manual, int orderItemId = 0)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            Prune(now);

            if (_claims.TryGetValue((kotId, kind, orderItemId), out var held))
            {
                if (held.Printed)
                    return (null, new ErrorDto
                    {
                        Message = "This ticket has already been printed.",
                        Code = "PRINT_ALREADY_DONE"
                    });

                if (!manual || now - held.At < UnconfirmedAfter)
                    return (null, new ErrorDto
                    {
                        Message = "This ticket is being printed by another screen.",
                        Code = "PRINT_IN_PROGRESS"
                    });
            }

            else if (!manual && kind == PrintClaimKind.Kot && sentAtUtc < _startedAtUtc)
            {
                // The restart lost the claims, so another print PC may already have printed this.
                // Cancellation slips are exempt: they print only from the live event.
                return (null, new ErrorDto
                {
                    Message = "Check whether this ticket was printed, then print it by hand.",
                    Code = "PRINT_NEEDS_CONFIRMATION"
                });
            }

            var token = Guid.NewGuid().ToString("N");
            _claims[(kotId, kind, orderItemId)] = new Entry(token, now, Printed: false);
            return (token, null);
        }
    }

    public bool Complete(int kotId, PrintClaimKind kind, string token, int orderItemId = 0)
    {
        lock (_gate)
        {
            if (!_claims.TryGetValue((kotId, kind, orderItemId), out var held) || held.Token != token)
                return false;

            _claims[(kotId, kind, orderItemId)] = held with { Printed = true };
            return true;
        }
    }

    public bool Release(int kotId, PrintClaimKind kind, string token, int orderItemId = 0)
    {
        lock (_gate)
        {
            if (!_claims.TryGetValue((kotId, kind, orderItemId), out var held) || held.Token != token || held.Printed)
                return false;

            return _claims.Remove((kotId, kind, orderItemId));
        }
    }

    public List<PrintClaimDto> GetAll()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            Prune(now);

            return _claims.Select(c => new PrintClaimDto
            {
                KOTID = c.Key.KotId,
                Kind = c.Key.Kind.ToString(),
                OrderItemID = c.Key.ItemId,
                State = c.Value.Printed ? "Printed"
                    : now - c.Value.At < UnconfirmedAfter ? "Printing"
                    : "Unconfirmed"
            }).ToList();
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var key in _claims.Where(c => now - c.Value.At > KeepFor).Select(c => c.Key).ToList())
            _claims.Remove(key);
    }
}
