using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class AuditLogService : IAuditLogService
{
    public const int MaxPageSize = 200;
    public const int DefaultDays = 7;
    public const int MaxRangeDays = 366;
    // actorId filter value for rows with no staff member. Staff IDs start at 1.
    public const int SystemActorId = 0;

    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;

    public AuditLogService(RMSDbContext db, IBusinessClock clock)
    {
        _db = db;
        _clock = clock;
    }

    private static ErrorDto Invalid(string message) => new() { Message = message, Code = "VALIDATION_ERROR" };

    public IReadOnlyList<AuditActionDto> GetActions() =>
        AuditActions.All
            .Select(a => new AuditActionDto { Code = a.Code, Label = a.Label, Module = a.Module })
            .ToList();

    public async Task<(AuditLogPageDto? page, ErrorDto? error)> GetAsync(AuditLogQueryDto q)
    {
        if (q.Page < 1) return (null, Invalid("page must be 1 or greater."));
        if (q.PageSize < 1 || q.PageSize > MaxPageSize)
            return (null, Invalid($"pageSize must be between 1 and {MaxPageSize}."));

        // Dates are business dates in the restaurant's time zone. Default: the last 7 business days,
        // so an unfiltered request can never scan the whole table.
        var end = q.EndDate ?? q.StartDate?.AddDays(DefaultDays - 1) ?? _clock.CurrentBusinessDate();
        if (q.EndDate == null && q.StartDate != null && end > _clock.CurrentBusinessDate())
            end = _clock.CurrentBusinessDate();
        var start = q.StartDate ?? end.AddDays(-(DefaultDays - 1));
        if (start > end) return (null, Invalid("startDate must not be after endDate."));
        if (end.DayNumber - start.DayNumber + 1 > MaxRangeDays)
            return (null, Invalid($"The date range cannot exceed {MaxRangeDays} days."));
        if (q.EntityId != null && string.IsNullOrWhiteSpace(q.EntityType))
            return (null, Invalid("entityType is required when entityId is given."));

        var (startUtc, endUtc) = _clock.ToUtcRange(start, end);

        var rows = _db.AuditLogs.AsNoTracking()
            .Where(a => a.Timestamp >= startUtc && a.Timestamp < endUtc);

        if (q.ActorId == SystemActorId) rows = rows.Where(a => a.StaffID == null);
        else if (q.ActorId != null) rows = rows.Where(a => a.StaffID == q.ActorId);
        if (!string.IsNullOrWhiteSpace(q.Actor))
        {
            var actor = q.Actor.Trim();
            rows = rows.Where(a => a.ActorUsername != null && a.ActorUsername.Contains(actor));
        }
        if (!string.IsNullOrWhiteSpace(q.Action))
        {
            var action = q.Action.Trim().ToUpperInvariant();
            rows = rows.Where(a => a.ActionType == action);
        }
        if (!string.IsNullOrWhiteSpace(q.EntityType))
        {
            var type = q.EntityType.Trim();
            rows = rows.Where(a => a.EntityName == type);
        }
        if (q.EntityId != null) rows = rows.Where(a => a.EntityID == q.EntityId);

        var total = await rows.CountAsync();

        var items = await rows
            .OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.AuditLogID)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(a => new AuditLogItemDto
            {
                Id = a.AuditLogID,
                Timestamp = a.Timestamp,
                ActorId = a.StaffID,
                ActorUsername = a.ActorUsername ?? (a.StaffID == null ? AuditActor.SystemName : null),
                ActorRole = a.ActorRole ?? (a.StaffID == null ? AuditActor.SystemName : null),
                Action = a.ActionType,
                Module = a.Module,
                EntityType = a.EntityName,
                EntityId = a.EntityID,
                Summary = a.Summary,
                Details = a.Details,
                ClientIp = a.ClientIp,
                CorrelationType = a.CorrelationType,
                CorrelationId = a.CorrelationID
            })
            .ToListAsync();

        foreach (var item in items)
            item.ActionLabel = AuditActions.Find(item.Action)?.Label ?? item.Action;

        return (new AuditLogPageDto { Total = total, Page = q.Page, PageSize = q.PageSize, Items = items }, null);
    }
}
