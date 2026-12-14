using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Authorization;
using RMS.API.Hubs;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/print-jobs")]
[Authorize(Roles = RoleNames.AdminCashierKitchen)]
public class PrintJobsController : ControllerBase
{
    private readonly IPrintJobService _jobs;
    private readonly IHubContext<OrderHub> _hub;
    private readonly ILogger<PrintJobsController> _logger;

    public PrintJobsController(IPrintJobService jobs, IHubContext<OrderHub> hub, ILogger<PrintJobsController> logger)
    {
        _jobs = jobs;
        _hub = hub;
        _logger = logger;
    }

    // Everyone here sees every job; a Cashier manages receipts, Kitchen Staff manage tickets.
    private PrintPermissions Allowed() => new(
        Receipts: User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Cashier),
        Kitchen: User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.KitchenStaff));

    // GET /api/print-jobs?status=Failed&hours=24
    [HttpGet]
    [ProducesResponseType<List<PrintJobDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] string? status = null, [FromQuery] int hours = 24)
    {
        var (jobs, error) = await _jobs.ListAsync(status, hours);
        return error != null ? BadRequest(error) : Ok(jobs);
    }

    // POST /api/print-jobs/5/retry
    [HttpPost("{id}/retry")]
    [ProducesResponseType<PrintJobDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Retry(int id) => await Respond(await _jobs.RetryAsync(id, Allowed()));

    // POST /api/print-jobs/5/dismiss
    [HttpPost("{id}/dismiss")]
    [ProducesResponseType<PrintJobDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Dismiss(int id) => await Respond(await _jobs.DismissAsync(id, Allowed()));

    // POST /api/print-jobs/reprint   { "type": "Receipt", "paymentID": 12 }
    [HttpPost("reprint")]
    [ProducesResponseType<PrintJobDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reprint(ReprintRequestDto dto)
    {
        var staffId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        return await Respond(await _jobs.ReprintAsync(dto, Allowed(), staffId));
    }

    private async Task<IActionResult> Respond((PrintJobDto? job, ErrorDto? error) result)
    {
        var (job, error) = result;

        if (error != null)
            return error.Code switch
            {
                "NOT_FOUND" => NotFound(error),
                "FORBIDDEN" => StatusCode(StatusCodes.Status403Forbidden, error),
                "PRINT_JOB_NOT_FAILED" or "SERVER_PRINTING_DISABLED" => Conflict(error),
                _ => BadRequest(error)
            };

        await _hub.Clients.All.TrySendAsync(_logger, "PrintJobChanged",
            new PrintJobChange(job!.PrintJobID, job.Type, job.Status));
        return Ok(job);
    }
}
