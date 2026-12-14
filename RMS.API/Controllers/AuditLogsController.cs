using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

// Read-only. There is intentionally no POST, PUT or DELETE: the audit log is append-only and is
// written only by the services (IAuditService).
[ApiController]
[Route("api/audit-logs")]
[Authorize(Roles = RoleNames.Admin)]
public class AuditLogsController : ControllerBase
{
    private readonly IAuditLogService _auditLogs;

    public AuditLogsController(IAuditLogService auditLogs) => _auditLogs = auditLogs;

    // GET /api/audit-logs?startDate=2026-11-01&endDate=2026-11-07&actorId=3&actor=sam&action=REFUND_CREATED
    //     &entityType=Payment&entityId=42&page=1&pageSize=50
    // Dates are Colombo business dates (yyyy-MM-dd). Default range: the last 7 business days.
    [HttpGet]
    [ProducesResponseType<AuditLogPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Get(
        [FromQuery] DateOnly? startDate,
        [FromQuery] DateOnly? endDate,
        [FromQuery] int? actorId,
        [FromQuery] string? actor,
        [FromQuery] string? action,
        [FromQuery] string? entityType,
        [FromQuery] int? entityId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        var (result, error) = await _auditLogs.GetAsync(new AuditLogQueryDto
        {
            StartDate = startDate,
            EndDate = endDate,
            ActorId = actorId,
            Actor = actor,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Page = page,
            PageSize = pageSize
        });
        if (error != null) return BadRequest(error);
        return Ok(result);
    }

    // GET /api/audit-logs/actions: action codes with friendly labels, for the filter dropdown.
    [HttpGet("actions")]
    [ProducesResponseType<IReadOnlyList<AuditActionDto>>(StatusCodes.Status200OK)]
    public IActionResult GetActions() => Ok(_auditLogs.GetActions());
}
