using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Authorization;
using RMS.API.Hubs;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = RoleNames.AdminOrCashier)]
public class ShiftsController : ControllerBase
{
    private readonly IShiftService _shiftService;

    private readonly IHubContext<OrderHub> _orderHub;
    private readonly ILogger<ShiftsController> _logger;

    public ShiftsController(
        IShiftService shiftService, IHubContext<OrderHub> orderHub, ILogger<ShiftsController> logger)
    {
        _shiftService = shiftService;
        _orderHub = orderHub;
        _logger = logger;
    }

    // OrderHub reaches every signed-in user, so this carries the shift id only. Each screen
    // reloads with its own permissions.
    private Task ShiftChangedAsync(int shiftID) =>
        _orderHub.Clients.All.TrySendAsync(_logger, "ShiftChanged", new { shiftID });

    // GET /api/shifts/open  (every open shift, Admin only)
    [HttpGet("open")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<List<OpenShiftSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOpenShifts() => Ok(await _shiftService.GetOpenShiftsAsync());

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    private string? GetRole() => User.FindFirst(ClaimTypes.Role)?.Value;

    // Cashiers are limited to their own shifts; Admin sees all (null = no filter).
    private int? ShiftOwnerFilter() =>
        string.Equals(GetRole(), RoleNames.Admin, StringComparison.OrdinalIgnoreCase)
            ? null
            : GetStaffID();

    // POST /api/shifts/open
    [HttpPost("open")]
    [ProducesResponseType<CashierShiftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> OpenShift(OpenShiftDto dto)
    {
        var (shift, error) = await _shiftService.OpenShiftAsync(dto, GetStaffID());
        if (error != null) return BadRequest(new { message = error });
        await ShiftChangedAsync(shift!.ShiftID);
        return Ok(shift);
    }

    // POST /api/shifts/{shiftID}/close
    [HttpPost("{shiftID}/close")]
    [ProducesResponseType<CashierShiftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CloseShift(int shiftID, CloseShiftDto dto)
    {
        var (shift, error) = await _shiftService.CloseShiftAsync(
            shiftID, dto, GetStaffID(), GetRole());
        if (error != null)
            return error.Code == "NOT_SHIFT_OWNER"
                ? StatusCode(StatusCodes.Status403Forbidden, error)
                : BadRequest(error);
        await ShiftChangedAsync(shiftID);
        return Ok(shift);
    }

    // GET /api/shifts/{shiftID}/close-preview?closingCash=1234.50
    // Read-only: same ownership rule and calculation as close.
    [HttpGet("{shiftID}/close-preview")]
    [ProducesResponseType<ShiftClosePreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetClosePreview(
        int shiftID, [FromQuery] decimal closingCash)
    {
        var (preview, error) = await _shiftService.GetClosePreviewAsync(
            shiftID, closingCash, GetStaffID(), GetRole());
        if (error != null)
            return error.Code switch
            {
                "SHIFT_NOT_FOUND" => NotFound(error),
                "NOT_SHIFT_OWNER" => StatusCode(StatusCodes.Status403Forbidden, error),
                _ => BadRequest(error)
            };
        return Ok(preview);
    }

    // GET /api/shifts/current
    [HttpGet("current")]
    [ProducesResponseType<CashierShiftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrentShift()
    {
        var (shift, error) = await _shiftService.GetCurrentShiftAsync(GetStaffID());
        if (error != null) return NotFound(new { message = error });
        return Ok(shift);
    }

    // GET /api/shifts/{shiftID}
    [HttpGet("{shiftID}")]
    [ProducesResponseType<CashierShiftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetShift(int shiftID)
    {
        var shift = await _shiftService.GetShiftByIdAsync(shiftID, ShiftOwnerFilter());
        if (shift == null) return NotFound();
        return Ok(shift);
    }

    // GET /api/shifts/history?startDate=YYYY-MM-DD&endDate=YYYY-MM-DD
    [HttpGet("history")]
    [ProducesResponseType<List<CashierShiftDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(
        [FromQuery] DateOnly? startDate,
        [FromQuery] DateOnly? endDate)
    {
        var shifts = await _shiftService.GetShiftHistoryAsync(startDate, endDate, ShiftOwnerFilter());
        return Ok(shifts);
    }

    // POST /api/shifts/{shiftID}/cash-movement
    [HttpPost("{shiftID}/cash-movement")]
    [ProducesResponseType<CashMovementDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RecordCashMovement(
        int shiftID, RecordCashMovementDto dto)
    {
        var (movement, error) = await _shiftService.RecordCashMovementAsync(
            shiftID, dto, GetStaffID(), GetRole());
        if (error != null)
            return error.Code == "NOT_SHIFT_OWNER"
                ? StatusCode(StatusCodes.Status403Forbidden, error)
                : BadRequest(new { message = error.Message });
        await ShiftChangedAsync(shiftID);
        return Ok(movement);
    }
}
