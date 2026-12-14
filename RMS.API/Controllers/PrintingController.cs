using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using System.Security.Claims;

namespace RMS.API.Controllers;

// Server-side printers: the ones installed on the PC the API runs on.
[ApiController]
[Route("api/printing")]
[Authorize(Roles = RoleNames.AdminCashierKitchen)]
public class PrintingController : ControllerBase
{
    private readonly IPrinterConfigService _printers;

    public PrintingController(IPrinterConfigService printers) => _printers = printers;

    // GET /api/printing/printers
    [HttpGet("printers")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<List<string>>(StatusCodes.Status200OK)]
    public IActionResult GetPrinters() => Ok(_printers.GetInstalledPrinters());

    // GET /api/printing/config
    [HttpGet("config")]
    [ProducesResponseType<PrinterConfigDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConfig() => Ok(await _printers.GetAsync());

    // PUT /api/printing/config
    [HttpPut("config")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<PrinterConfigDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateConfig(UpdatePrinterConfigDto dto)
    {
        var staffId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var (config, error) = await _printers.UpdateAsync(dto, staffId);
        return error != null ? BadRequest(error) : Ok(config);
    }

    // POST /api/printing/test   { "target": "Kitchen" }
    [HttpPost("test")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> TestPrint(TestPrintRequestDto dto)
    {
        // Only an Admin may name a printer; others test the saved one.
        if (!string.IsNullOrWhiteSpace(dto.PrinterName) && !User.IsInRole(RoleNames.Admin))
            return StatusCode(StatusCodes.Status403Forbidden,
                new ErrorDto { Message = "Only an Admin can choose the printer to test.", Code = "FORBIDDEN" });

        var error = await _printers.TestPrintAsync(dto.Target, dto.PrinterName);
        return error != null ? BadRequest(error) : NoContent();
    }
}
