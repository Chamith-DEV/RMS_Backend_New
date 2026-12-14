using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// Read-only access to the audit log. There is deliberately no update or delete method.
public interface IAuditLogService
{
    // error.Code is VALIDATION_ERROR.
    Task<(AuditLogPageDto? page, ErrorDto? error)> GetAsync(AuditLogQueryDto query);
    IReadOnlyList<AuditActionDto> GetActions();
}
