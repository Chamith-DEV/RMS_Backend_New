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
[Authorize]
public class SettingsController : ControllerBase
{
    private readonly ISettingsService _settingsService;
    private readonly IHubContext<OrderHub> _orderHub;
    private readonly ILogger<SettingsController> _logger;

    public SettingsController(
        ISettingsService settingsService,
        IHubContext<OrderHub> orderHub,
        ILogger<SettingsController> logger)
    {
        _settingsService = settingsService;
        _orderHub = orderHub;
        _logger = logger;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    // GET /api/settings — any logged-in user (POS, KDS and print stations need it).
    [HttpGet]
    [ProducesResponseType<SettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get() =>
        Ok(await _settingsService.GetAsync());

    // PUT /api/settings — Admin only.
    [HttpPut]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<SettingsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update(UpdateSettingsDto dto)
    {
        var (settings, error) = await _settingsService.UpdateAsync(dto, GetStaffID());
        if (error != null) return BadRequest(error);

        // Saved already; a failed broadcast is logged, not returned as an error.
        await _orderHub.Clients.All.TrySendAsync(_logger, "SettingsChanged", settings);

        return Ok(settings);
    }
}
