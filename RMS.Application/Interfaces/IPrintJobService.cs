using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// Which job types the signed-in role may retry, dismiss or reprint.
public sealed record PrintPermissions(bool Receipts, bool Kitchen);

public interface IPrintJobService
{
    Task<(List<PrintJobDto> jobs, ErrorDto? error)> ListAsync(string? status, int hours);

    // Errors: NOT_FOUND, FORBIDDEN, SERVER_PRINTING_DISABLED, PRINT_JOB_NOT_FAILED.
    Task<(PrintJobDto? job, ErrorDto? error)> RetryAsync(int printJobId, PrintPermissions allowed);
    Task<(PrintJobDto? job, ErrorDto? error)> DismissAsync(int printJobId, PrintPermissions allowed);

    // Errors: INVALID_PARAMETER, NOT_FOUND, FORBIDDEN, SERVER_PRINTING_DISABLED.
    Task<(PrintJobDto? job, ErrorDto? error)> ReprintAsync(ReprintRequestDto dto, PrintPermissions allowed, int staffId);

    // Why a browser must not print this ticket itself, or null. Errors: PRINT_ALREADY_DONE,
    // SERVER_PRINTING_ENABLED (automatic claims only).
    Task<ErrorDto?> BrowserClaimBlockAsync(int kotId, PrintClaimKind kind, bool manual, int orderItemId = 0);

    // Tickets the server printed in the last 12 hours, in the shape of browser print claims.
    Task<List<PrintClaimDto>> ServerPrintedClaimsAsync();
}
