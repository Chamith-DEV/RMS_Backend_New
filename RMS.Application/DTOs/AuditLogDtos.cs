namespace RMS.Application.DTOs;

// Timestamps are UTC (datetime2, serialised without a "Z"), like every other timestamp in the API.
public class AuditLogItemDto
{
    public int Id { get; set; }
    public DateTime Timestamp { get; set; }
    // Null for rows written by the system itself.
    public int? ActorId { get; set; }
    public string? ActorUsername { get; set; }
    public string? ActorRole { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public string? Summary { get; set; }
    // Compact JSON string (before/after of non-sensitive fields), or null.
    public string? Details { get; set; }
    public string? ClientIp { get; set; }
    public string? CorrelationType { get; set; }
    public int? CorrelationId { get; set; }
}

public class AuditLogPageDto
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<AuditLogItemDto> Items { get; set; } = new();
}

public class AuditActionDto
{
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
}

public class AuditLogQueryDto
{
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public int? ActorId { get; set; }
    public string? Actor { get; set; }
    public string? Action { get; set; }
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
