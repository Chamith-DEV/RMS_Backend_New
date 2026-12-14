using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Authorization;
using RMS.API.Hubs;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using System.Security.Claims;
using RMS.API.Documents;
using QuestPDF.Fluent;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class KitchenController : ControllerBase
{
    private readonly IKitchenService _kitchenService;
    private readonly IHubContext<KitchenHub> _kitchenHub;
    private readonly ISettingsService _settingsService;
    private readonly IPrintClaimService _printClaims;
    private readonly IPrintJobService _printJobs;

    private readonly ILogger<KitchenController> _logger;

    public KitchenController(
        IKitchenService kitchenService,
        IHubContext<KitchenHub> kitchenHub,
        ISettingsService settingsService,
        IPrintClaimService printClaims,
        IPrintJobService printJobs,
        ILogger<KitchenController> logger)
    {
        _kitchenService = kitchenService;
        _kitchenHub = kitchenHub;
        _settingsService = settingsService;
        _printClaims = printClaims;
        _printJobs = printJobs;
        _logger = logger;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    private async Task<bool> IsPrintOnlyAsync() =>
        (await _settingsService.GetCurrentAsync()).KitchenMode == KitchenMode.PrintOnly;

    private static ErrorDto KitchenDisplayDisabled() => new()
    {
        Message = "Kitchen display is disabled.",
        Code = "KITCHEN_DISPLAY_DISABLED"
    };

    // GET /api/kitchen/tickets?station=Kitchen
    [HttpGet("tickets")]
    [ProducesResponseType<List<KitchenTicketDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetTickets([FromQuery] string station = "Kitchen")
    {
        var (tickets, error) = await _kitchenService.GetTicketsByStationAsync(station);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = "INVALID_STATION" });
        return Ok(tickets);
    }

    // GET /api/kitchen/tickets/active?station=Kitchen
    [HttpGet("tickets/active")]
    [ProducesResponseType<List<KitchenTicketDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetActiveTickets([FromQuery] string station = "Kitchen")
    {
        var (tickets, error) = await _kitchenService.GetActiveTicketsByStationAsync(station);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = "INVALID_STATION" });
        return Ok(tickets);
    }

    // PATCH /api/kitchen/tickets/5/accept
    [HttpPatch("tickets/{id}/accept")]
    [Authorize(Roles = RoleNames.AdminOrKitchenStaff)]
    [ProducesResponseType<KitchenTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Accept(int id)
    {
        if (await IsPrintOnlyAsync()) return BadRequest(KitchenDisplayDisabled());

        var (ticket, error) = await _kitchenService.AcceptTicketAsync(id, GetStaffID());
        if (error != null) return BadRequest(new { message = error });

        await _kitchenHub.Clients
            .Group(ticket!.Station)
            .TrySendAsync(_logger, "TicketUpdated", ticket);

        return Ok(ticket);
    }

    // PATCH /api/kitchen/tickets/5/ready
    [HttpPatch("tickets/{id}/ready")]
    [Authorize(Roles = RoleNames.AdminOrKitchenStaff)]
    [ProducesResponseType<KitchenTicketDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> MarkReady(int id)
    {
        if (await IsPrintOnlyAsync()) return BadRequest(KitchenDisplayDisabled());

        var (ticket, error) = await _kitchenService.MarkReadyAsync(id, GetStaffID());
        if (error != null) return BadRequest(new { message = error });

        await _kitchenHub.Clients
            .Group(ticket!.Station)
            .TrySendAsync(_logger, "TicketUpdated", ticket);

        return Ok(ticket);
    }

    // ---------------------------------------------------------------
    // PRINT CLAIMS: one auto-print per ticket across tabs and print PCs
    // ---------------------------------------------------------------

    // GET /api/kitchen/print-claims
    [HttpGet("print-claims")]
    [Authorize(Roles = RoleNames.AdminOrKitchenStaff)]
    [ProducesResponseType<List<PrintClaimDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPrintClaims()
    {
        // Tickets the server printed count as printed too, so a browser never repeats them.
        var server = await _printJobs.ServerPrintedClaimsAsync();
        var browser = _printClaims.GetAll()
            .Where(c => !server.Any(s => s.KOTID == c.KOTID && s.Kind == c.Kind && s.OrderItemID == c.OrderItemID));
        return Ok(server.Concat(browser).ToList());
    }

    // POST /api/kitchen/tickets/5/print-claim   { "kind": "Kot", "manual": false }
    [HttpPost("tickets/{id}/print-claim")]
    [Authorize(Roles = RoleNames.AdminOrKitchenStaff)]
    [ProducesResponseType<PrintClaimTokenDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ClaimPrint(int id, PrintClaimRequestDto dto)
    {
        if (!TryParseKind(dto.Kind, out var kind)) return BadRequest(InvalidKind());
        var itemId = kind == PrintClaimKind.Void ? dto.OrderItemID : 0;
        if (kind == PrintClaimKind.Void && itemId <= 0) return BadRequest(InvalidKind());

        var sentAt = await _kitchenService.GetSentAtAsync(id);
        if (sentAt == null)
            return NotFound(new ErrorDto { Message = "Kitchen ticket not found.", Code = "NOT_FOUND" });

        var serverBlock = await _printJobs.BrowserClaimBlockAsync(id, kind, dto.Manual, itemId);
        if (serverBlock != null) return Conflict(serverBlock);

        var (token, error) = _printClaims.Claim(id, kind, sentAt.Value, dto.Manual, itemId);
        if (error != null) return Conflict(error);

        return Ok(new PrintClaimTokenDto { Kind = kind.ToString(), Token = token!, OrderItemID = itemId });
    }

    // POST /api/kitchen/tickets/5/print-claim/complete   (the printer accepted the job)
    [HttpPost("tickets/{id}/print-claim/complete")]
    [Authorize(Roles = RoleNames.AdminOrKitchenStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public IActionResult CompletePrint(int id, PrintClaimTokenDto dto)
    {
        if (!TryParseKind(dto.Kind, out var kind)) return BadRequest(InvalidKind());
        return _printClaims.Complete(id, kind, dto.Token, dto.OrderItemID) ? NoContent() : Conflict(ClaimNotHeld());
    }

    // POST /api/kitchen/tickets/5/print-claim/release   (the print failed)
    [HttpPost("tickets/{id}/print-claim/release")]
    [Authorize(Roles = RoleNames.AdminOrKitchenStaff)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public IActionResult ReleasePrint(int id, PrintClaimTokenDto dto)
    {
        if (!TryParseKind(dto.Kind, out var kind)) return BadRequest(InvalidKind());
        return _printClaims.Release(id, kind, dto.Token, dto.OrderItemID) ? NoContent() : Conflict(ClaimNotHeld());
    }

    private static bool TryParseKind(string value, out PrintClaimKind kind) =>
        Enum.TryParse(value, ignoreCase: true, out kind) && Enum.IsDefined(kind);

    private static ErrorDto InvalidKind() => new()
    {
        Message = "kind must be Kot, Cancel or Void (with an orderItemID).",
        Code = "INVALID_PARAMETER"
    };

    private static ErrorDto ClaimNotHeld() => new()
    {
        Message = "This print claim is no longer held.",
        Code = "PRINT_CLAIM_NOT_HELD"
    };

    // GET /api/kitchen/tickets/{id}/pdf?format=Thermal80mm|Thermal58mm|A4
    // Without ?format the KotFormat from restaurant settings is used.
    [HttpGet("tickets/{id}/pdf")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTicketPdf(
    int id,
    [FromQuery] string? format = null,
    [FromQuery] bool isReprint = false)
    {
        if (string.IsNullOrEmpty(format))
            format = (await _settingsService.GetCurrentAsync()).KotFormat;

        var (kitchenTickets, _) = await _kitchenService.GetTicketsByStationAsync("Kitchen");
        var (barTickets, _) = await _kitchenService.GetTicketsByStationAsync("Bar");
        var allTickets = kitchenTickets.Concat(barTickets).ToList();
        var ticket = allTickets.FirstOrDefault(t => t.KOTID == id);

        if (ticket == null)
            return NotFound(new { message = "Kitchen ticket not found." });

        if (!Enum.TryParse<ReceiptFormat>(format, ignoreCase: true, out var receiptFormat)
            || !Enum.IsDefined(receiptFormat))
            return BadRequest(new
            {
                message = "Invalid format. Use Thermal80mm, Thermal58mm, or A4."
            });

        var document = new KitchenTicketDocument(ticket, receiptFormat, isReprint);
        var pdf = document.GeneratePdf();

        var filename = isReprint
            ? $"KOT-{ticket.DailyKOTNumber:D3}_ORDER-{ticket.DailyOrderNumber:D4}_REPRINT_{format}.pdf"
            : $"KOT-{ticket.DailyKOTNumber:D3}_ORDER-{ticket.DailyOrderNumber:D4}_{format}.pdf";

        return File(pdf, "application/pdf", filename);
    }
}
