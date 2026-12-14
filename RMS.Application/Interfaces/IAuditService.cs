namespace RMS.Application.Interfaces;

// Who is performing the current action. Comes from the signed-in user's token claims.
public sealed record AuditActor(int? StaffId, string? Username, string? Role)
{
    public const string SystemName = "System";

    // The application acting on its own (a background worker): no staff member.
    public static readonly AuditActor System = new(null, SystemName, SystemName);
}

// Supplies the actor and client address of the current request, so services do not need extra
// parameters. Implemented in the API project over HttpContext (forwarded-headers aware).
public interface IAuditContext
{
    AuditActor? Actor { get; }
    string? ClientIp { get; }
}

// One audit event. Build it with the static helpers; never put passwords, hashes, tokens, keys,
// connection strings, card data or customer phone/email in Summary or Details.
public sealed class AuditEntry
{
    public AuditEntry(string action, string entityType, int? entityId, string summary)
    {
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Summary = summary;
    }

    public string Action { get; }
    public string EntityType { get; }
    public int? EntityId { get; }
    public string Summary { get; }

    // Small, hand-picked, non-sensitive facts (before/after). Serialised compactly and capped.
    public IReadOnlyDictionary<string, object?>? Details { get; init; }

    // Optional pointer to a related record, e.g. ("Order", 123) or ("Shift", 7).
    public string? CorrelationType { get; init; }
    public int? CorrelationId { get; init; }

    // Only for events with no signed-in user (failed logins). Normally null: the actor comes from the request.
    public AuditActor? ActorOverride { get; init; }

    public static IReadOnlyDictionary<string, object?> D(params (string key, object? value)[] pairs)
    {
        var d = new Dictionary<string, object?>(pairs.Length);
        foreach (var (key, value) in pairs) d[key] = value;
        return d;
    }

    // Invariant, culture-free money text for summaries.
    public static string Money(decimal amount) =>
        amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}

public interface IAuditService
{
    // TIER A: adds the audit row to the current DbContext WITHOUT saving. The caller's own
    // SaveChangesAsync (inside its transaction) writes it together with the business change, so
    // the change and its record succeed or fail together. Call it after the last
    // ChangeTracker.Clear() and before the final SaveChangesAsync(). Never throws.
    void Record(AuditEntry entry);

    // TIER B: writes the row AFTER the business operation, using its own DbContext in its own
    // scope. A failure is logged and swallowed; it can never affect the business result.
    Task RecordBestEffortAsync(AuditEntry entry);
}
