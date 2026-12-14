using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Authorization;
using RMS.API.Hubs;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

// Every signed-in role records its own working time; the person is always taken from the token.
// Seeing and changing other people's sessions is Admin only.
[ApiController]
[Route("api/work-sessions")]
[Authorize]
public class WorkSessionsController : ControllerBase
{
    private readonly IWorkSessionService _work;
    private readonly IHubContext<OrderHub> _orderHub;
    private readonly ILogger<WorkSessionsController> _logger;

    public WorkSessionsController(
        IWorkSessionService work, IHubContext<OrderHub> orderHub, ILogger<WorkSessionsController> logger)
    {
        _work = work;
        _orderHub = orderHub;
        _logger = logger;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    // OrderHub reaches every signed-in user, so this carries the session id only.
    private async Task<IActionResult> ResultAsync(WorkSessionDto? session, ErrorDto? error)
    {
        if (error != null)
            return error.Code == "WORK_SESSION_NOT_FOUND" ? NotFound(error) : BadRequest(error);

        await _orderHub.Clients.All.TrySendAsync(
            _logger, "WorkSessionChanged", new { workSessionID = session!.WorkSessionID });
        return Ok(session);
    }

    // GET /api/work-sessions/me
    [HttpGet("me")]
    [ProducesResponseType<MyWorkDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMine() => Ok(await _work.GetMineAsync(GetStaffID()));

    // POST /api/work-sessions/clock-in
    [HttpPost("clock-in")]
    [ProducesResponseType<WorkSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ClockIn()
    {
        var (session, error) = await _work.ClockInAsync(GetStaffID());
        return await ResultAsync(session, error);
    }

    // POST /api/work-sessions/clock-out
    [HttpPost("clock-out")]
    [ProducesResponseType<WorkSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ClockOut()
    {
        var (session, error) = await _work.ClockOutAsync(GetStaffID());
        return await ResultAsync(session, error);
    }

    // GET /api/work-sessions/open
    [HttpGet("open")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<List<WorkSessionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOpen() => Ok(await _work.GetOpenAsync());

    // GET /api/work-sessions?startDate=YYYY-MM-DD&endDate=YYYY-MM-DD&staffId=3
    [HttpGet]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<WorkReportDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetReport(
        [FromQuery] DateOnly? startDate, [FromQuery] DateOnly? endDate, [FromQuery] int? staffId)
    {
        var (report, error) = await _work.GetReportAsync(startDate, endDate, staffId);
        return error != null ? BadRequest(error) : Ok(report);
    }

    // POST /api/work-sessions/{id}/close
    [HttpPost("{id:int}/close")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<WorkSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Close(int id, AdminClockOutDto dto)
    {
        var (session, error) = await _work.AdminCloseAsync(id, dto, GetStaffID());
        return await ResultAsync(session, error);
    }

    // PUT /api/work-sessions/{id}/clock-out
    [HttpPut("{id:int}/clock-out")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<WorkSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Correct(int id, AdminClockOutDto dto)
    {
        var (session, error) = await _work.AdminCorrectAsync(id, dto, GetStaffID());
        return await ResultAsync(session, error);
    }
}
