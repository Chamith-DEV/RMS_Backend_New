using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ModifiersController : ControllerBase
{
    private readonly IMenuService _menuService;

    public ModifiersController(IMenuService menuService)
    {
        _menuService = menuService;
    }

    [HttpGet]
    [ProducesResponseType<List<ModifierDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll() =>
        Ok(await _menuService.GetAllModifiersAsync());

    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ModifierDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateModifierDto dto)
    {
        var (mod, error) = await _menuService.CreateModifierAsync(dto);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = error == RMS.Application.Services.MenuService.InvalidStationMessage ? "INVALID_STATION" : "VALIDATION_ERROR" });
        return Ok(mod);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ModifierDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, UpdateModifierDto dto)
    {
        var (mod, error) = await _menuService.UpdateModifierAsync(id, dto);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = error == RMS.Application.Services.MenuService.InvalidStationMessage ? "INVALID_STATION" : "VALIDATION_ERROR" });
        if (mod == null) return NotFound();
        return Ok(mod);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        var success = await _menuService.DeleteModifierAsync(id);
        if (!success) return NotFound();
        return NoContent();
    }

    // POST /api/modifiers/link/menuitem/3/modifier/1
    [HttpPost("link/menuitem/{menuItemId}/modifier/{modifierId}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> LinkToMenuItem(int menuItemId, int modifierId)
    {
        var success = await _menuService.AddModifierToMenuItemAsync(menuItemId, modifierId);
        if (!success) return Conflict(new { message = "Modifier already linked to this item." });
        return Ok(new { message = "Modifier linked successfully." });
    }

    // DELETE /api/modifiers/link/menuitem/3/modifier/1
    [HttpDelete("link/menuitem/{menuItemId}/modifier/{modifierId}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnlinkFromMenuItem(int menuItemId, int modifierId)
    {
        var success = await _menuService.RemoveModifierFromMenuItemAsync(menuItemId, modifierId);
        if (!success) return NotFound();
        return NoContent();
    }
}
