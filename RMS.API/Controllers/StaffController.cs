using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/staff")]
[Authorize(Roles = RoleNames.Admin)]
public class StaffController : ControllerBase
{
    private readonly IStaffService _staff;

    public StaffController(IStaffService staff)
    {
        _staff = staff;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    private IActionResult Fail(ErrorDto error) => error.Code switch
    {
        "NOT_FOUND" => NotFound(error),
        "USERNAME_TAKEN" or "LAST_ADMIN" => Conflict(error),
        "CANNOT_MODIFY_SELF" => StatusCode(StatusCodes.Status403Forbidden, error),
        _ => BadRequest(error)
    };

    // GET /api/staff?role=Waiter&isActive=true
    [HttpGet]
    [ProducesResponseType<List<StaffDetailDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] string? role, [FromQuery] bool? isActive)
    {
        var (items, error) = await _staff.ListAsync(role, isActive);
        return error != null ? Fail(error) : Ok(items);
    }

    // GET /api/staff/5
    [HttpGet("{id:int}")]
    [ProducesResponseType<StaffDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int id)
    {
        var staff = await _staff.GetAsync(id);
        return staff == null
            ? NotFound(new ErrorDto { Code = "NOT_FOUND", Message = "Staff member not found." })
            : Ok(staff);
    }

    // POST /api/staff
    [HttpPost]
    [ProducesResponseType<StaffDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateStaffDto dto)
    {
        var (staff, error) = await _staff.CreateAsync(dto);
        if (error != null) return Fail(error);
        return CreatedAtAction(nameof(Get), new { id = staff!.StaffID }, staff);
    }

    // PUT /api/staff/5
    [HttpPut("{id:int}")]
    [ProducesResponseType<StaffDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, UpdateStaffDto dto)
    {
        var (staff, error) = await _staff.UpdateAsync(id, dto, GetStaffID());
        return error != null ? Fail(error) : Ok(staff);
    }

    // PATCH /api/staff/5/active   { "isActive": false }
    [HttpPatch("{id:int}/active")]
    [ProducesResponseType<StaffDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetActive(int id, SetStaffActiveDto dto)
    {
        if (dto.IsActive == null)
            return BadRequest(new ErrorDto { Code = "VALIDATION_ERROR", Message = "isActive is required." });

        var (staff, error) = await _staff.SetActiveAsync(id, dto.IsActive.Value, GetStaffID());
        return error != null ? Fail(error) : Ok(staff);
    }

    // POST /api/staff/5/unlock : ends a temporary lock after repeated failed sign-ins.
    // 200 either way ("Account unlocked." / "The account was not locked."); 404 for an unknown id.
    [HttpPost("{id:int}/unlock")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unlock(int id)
    {
        var (wasLocked, error) = await _staff.UnlockAsync(id);
        if (error != null) return Fail(error);
        return Ok(new { message = wasLocked ? "Account unlocked." : "The account was not locked." });
    }

    // POST /api/staff/5/reset-password   { "temporaryPassword": "..." }
    [HttpPost("{id:int}/reset-password")]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetPassword(int id, ResetStaffPasswordDto dto)
    {
        var error = await _staff.ResetPasswordAsync(id, dto);
        if (error != null) return Fail(error);
        return Ok(new { message = "Password reset. The user must change it at next sign-in." });
    }
}
