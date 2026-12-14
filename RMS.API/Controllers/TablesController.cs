using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TablesController : ControllerBase
{
    private readonly IReservationService _reservationService;

    public TablesController(IReservationService reservationService)
    {
        _reservationService = reservationService;
    }

    private string? GetRole() => User.FindFirst(ClaimTypes.Role)?.Value;

    private IActionResult TableError(string error) => error switch
    {
        ReservationService.TableHasOpenOrderMessage =>
            BadRequest(new ErrorDto { Message = error, Code = "TABLE_HAS_OPEN_ORDER" }),
        ReservationService.InvalidTableTransitionMessage =>
            BadRequest(new ErrorDto { Message = error, Code = "INVALID_TABLE_TRANSITION" }),
        ReservationService.TableHasHistoryMessage =>
            BadRequest(new ErrorDto { Message = error, Code = "TABLE_HAS_HISTORY" }),
        _ => BadRequest(new { message = error })
    };

    // GET /api/tables
    [HttpGet]
    [ProducesResponseType<List<RestaurantTableDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll() =>
        Ok(await _reservationService.GetAllTablesAsync(GetRole()));

    // GET /api/tables/available
    [HttpGet("available")]
    [ProducesResponseType<List<RestaurantTableDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailable() =>
        Ok(await _reservationService.GetAvailableTablesAsync(GetRole()));

    // GET /api/tables/5
    [HttpGet("{id}")]
    [ProducesResponseType<RestaurantTableDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var table = await _reservationService.GetTableByIdAsync(id, GetRole());
        if (table == null) return NotFound();
        return Ok(table);
    }

    // POST /api/tables
    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<RestaurantTableDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateTableDto dto)
    {
        var (table, error) = await _reservationService.CreateTableAsync(dto);
        if (error != null) return BadRequest(new { message = error });
        return CreatedAtAction(nameof(GetById), new { id = table!.TableID }, table);
    }

    // PUT /api/tables/5
    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<RestaurantTableDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update(int id, UpdateTableDto dto)
    {
        var (table, error) = await _reservationService.UpdateTableAsync(id, dto, GetRole());
        if (error != null) return TableError(error);
        if (table == null) return NotFound();
        return Ok(table);
    }

    // PATCH /api/tables/5/status
    [HttpPatch("{id}/status")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<RestaurantTableDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateStatus(int id, UpdateTableStatusDto dto)
    {
        var (table, error) = await _reservationService.UpdateTableStatusAsync(id, dto.Status, GetRole());
        if (error != null) return TableError(error);
        if (table == null) return NotFound();
        return Ok(table);
    }

    // DELETE /api/tables/5
    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete(int id)
    {
        var (success, error) = await _reservationService.DeleteTableAsync(id);
        if (error != null) return TableError(error);
        return NoContent();
    }
}
