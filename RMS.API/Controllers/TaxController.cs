using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TaxController : ControllerBase
{
    private readonly ITaxService _taxService;

    public TaxController(ITaxService taxService)
    {
        _taxService = taxService;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    // GET /api/tax/current
    // Any authenticated staff can see the current rate —
    // the billing screen needs to display it.
    [HttpGet("current")]
    [ProducesResponseType<TaxSettingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrent()
    {
        var setting = await _taxService.GetActiveTaxRateAsync();
        if (setting == null)
            return NotFound(new { message = "No active tax rate configured." });
        return Ok(setting);
    }

    // GET /api/tax/history
    // Full audit trail of every rate change — Admin only.
    [HttpGet("history")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<List<TaxSettingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory() =>
        Ok(await _taxService.GetTaxHistoryAsync());

    // POST /api/tax
    // Set a new active tax rate — Admin only.
    // The previous rate is preserved as history, never deleted.
    [HttpPost]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<TaxSettingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetRate(SetTaxRateDto dto)
    {
        var (setting, error) = await _taxService.SetTaxRateAsync(dto, GetStaffID());
        if (error != null) return BadRequest(error);
        return Ok(setting);
    }

    // GET /api/tax/impact
    // How many open bills a rate change would affect — Admin only.
    [HttpGet("impact")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType<TaxImpactDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetImpact() =>
        Ok(await _taxService.GetImpactAsync());
}