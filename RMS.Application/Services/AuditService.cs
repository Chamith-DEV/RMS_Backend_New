using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class AuditService : IAuditService
{
    private const int DetailsStringMaxLength = 200;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    // Number of audit events that could not be recorded because no signed-in actor was available.
    // Every increment is also logged as an error. Expected to stay 0.
    private static long _missingActorCount;
    public static long MissingActorCount => Interlocked.Read(ref _missingActorCount);

    private readonly RMSDbContext _db;
    private readonly IAuditContext _context;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AuditService> _logger;

    public AuditService(RMSDbContext db, IAuditContext context,
        IServiceScopeFactory scopes, ILogger<AuditService> logger)
    {
        _db = db;
        _context = context;
        _scopes = scopes;
        _logger = logger;
    }

    // TIER A. Adds to the tracker only; the caller's SaveChangesAsync writes it with the business change.
    public void Record(AuditEntry entry)
    {
        try
        {
            var row = Build(entry, tierA: true);
            if (row != null) _db.AuditLogs.Add(row);
        }
        catch (Exception ex)
        {
            // Building a row must never break a business operation; it only reads small values.
            _logger.LogError("Audit row for {Action} could not be built ({ErrorType}).",
                entry.Action, ex.GetType().Name);
        }
    }

    // TIER B. Own scope, own DbContext, after the business operation. Failures are swallowed.
    public async Task RecordBestEffortAsync(AuditEntry entry)
    {
        try
        {
            var row = Build(entry, tierA: false);
            if (row == null) return;

            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RMSDbContext>();
            db.AuditLogs.Add(row);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Best-effort audit row for {Action} was not written ({ErrorType}).",
                entry.Action, ex.GetType().Name);
        }
    }

    private AuditLog? Build(AuditEntry entry, bool tierA)
    {
        var actor = entry.ActorOverride ?? _context.Actor;
        if (actor == null)
        {
            var count = Interlocked.Increment(ref _missingActorCount);
            if (tierA)
                _logger.LogError(
                    "AUDIT EVENT NOT RECORDED: {Action} on {EntityType} {EntityId} had no signed-in actor. " +
                    "The business operation was NOT blocked. Missing-actor count since start: {Count}.",
                    entry.Action, entry.EntityType, entry.EntityId, count);
            else
                _logger.LogWarning(
                    "Audit event {Action} skipped: no signed-in actor. Missing-actor count since start: {Count}.",
                    entry.Action, count);
            return null;
        }

        return new AuditLog
        {
            StaffID = actor.StaffId,
            ActorUsername = Cut(actor.Username, AuditLog.ActorUsernameMaxLength),
            ActorRole = Cut(actor.Role, AuditLog.ActorRoleMaxLength),
            Module = AuditActions.Find(entry.Action)?.Module ?? "Other",
            ActionType = Cut(entry.Action, AuditLog.ActionTypeMaxLength)!,
            EntityName = Cut(entry.EntityType, AuditLog.EntityNameMaxLength),
            EntityID = entry.EntityId,
            Summary = Cut(entry.Summary, AuditLog.SummaryMaxLength),
            Details = SerialiseDetails(entry.Details),
            ClientIp = Cut(_context.ClientIp, AuditLog.ClientIpMaxLength),
            CorrelationType = Cut(entry.CorrelationType, AuditLog.CorrelationTypeMaxLength),
            CorrelationID = entry.CorrelationId,
            Timestamp = DateTime.UtcNow
        };
    }

    private static string? Cut(string? value, int max)
    {
        if (value == null) return null;
        return value.Length <= max ? value : value[..max];
    }

    // Compact JSON. Long strings are shortened; if the result is still too large, a marker is stored
    // instead (cutting JSON in the middle would produce invalid JSON).
    private static string? SerialiseDetails(IReadOnlyDictionary<string, object?>? details)
    {
        if (details == null || details.Count == 0) return null;

        var clean = new Dictionary<string, object?>(details.Count);
        foreach (var (key, value) in details)
            clean[key] = value is string s ? Cut(s, DetailsStringMaxLength) : value;

        var json = JsonSerializer.Serialize(clean, Json);
        return json.Length <= AuditLog.DetailsMaxLength ? json : "{\"truncated\":true}";
    }
}
