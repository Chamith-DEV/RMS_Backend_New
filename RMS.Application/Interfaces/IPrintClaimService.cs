using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// Makes sure one kitchen ticket is auto-printed by only one browser: a tab asks for the claim
// before it sends anything to the printer. Shared by every print PC, so it lives on the server.
public interface IPrintClaimService
{
    // Returns the claim token, or an error with code PRINT_ALREADY_DONE, PRINT_IN_PROGRESS or
    // PRINT_NEEDS_CONFIRMATION (a ticket sent before the API started: its claims are unknown).
    // manual = a person pressed "Print now": may take over a claim that was never completed.
    (string? token, ErrorDto? error) Claim(int kotId, PrintClaimKind kind, DateTime sentAtUtc, bool manual, int orderItemId = 0);

    // Both return false when the token no longer holds the claim.
    bool Complete(int kotId, PrintClaimKind kind, string token, int orderItemId = 0);
    bool Release(int kotId, PrintClaimKind kind, string token, int orderItemId = 0);

    List<PrintClaimDto> GetAll();
}
