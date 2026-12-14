using RMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MenuItemsController : ControllerBase
{
    private readonly IMenuService _menuService;

    public MenuItemsController(IMenuService menuService)
    {
        _menuService = menuService;
    }

    // GET /api/menuitems
    [HttpGet]
    [ProducesResponseType<List<MenuItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll()
    {
        var items = await _menuService.GetAllMenuItemsAsync();
        return Ok(items);
    }

    // GET /api/menuitems/available
    [HttpGet("available")]
    [ProducesResponseType<List<MenuItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailable()
    {
        var items = await _menuService.GetAvailableMenuItemsAsync();
        return Ok(items);
    }

    // GET /api/menuitems/5
    [HttpGet("{id}")]
    [ProducesResponseType<MenuItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var item = await _menuService.GetMenuItemByIdAsync(id);
        if (item == null) return NotFound();
        return Ok(item);
    }

    // POST /api/menuitems
    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<MenuItemDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateMenuItemDto dto)
    {
        var (item, error) = await _menuService.CreateMenuItemAsync(dto);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = error == RMS.Application.Services.MenuService.InvalidStationMessage ? "INVALID_STATION" : "VALIDATION_ERROR" });
        return CreatedAtAction(nameof(GetById), new { id = item!.MenuItemID }, item);
    }

    // PUT /api/menuitems/5
    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<MenuItemDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, UpdateMenuItemDto dto)
    {
        var (item, error) = await _menuService.UpdateMenuItemAsync(id, dto);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = error == RMS.Application.Services.MenuService.InvalidStationMessage ? "INVALID_STATION" : "VALIDATION_ERROR" });
        if (item == null) return NotFound();
        return Ok(item);
    }

    // PATCH /api/menuitems/5/toggle-availability
    [HttpPatch("{id}/toggle-availability")]
    [Authorize(Roles = RoleNames.AdminCashierKitchen)]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ToggleAvailability(int id)
    {
        var success = await _menuService.ToggleAvailabilityAsync(id);
        if (!success) return NotFound();
        return Ok(new { message = "Availability toggled successfully." });
    }

    // DELETE /api/menuitems/5
    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        var (success, error) = await _menuService.DeleteMenuItemAsync(id);
        if (error != null)
            return BadRequest(new ErrorDto
            {
                Message = error,
                Code = error == MenuService.MenuItemInDiscountMessage
                    ? "MENU_ITEM_IN_DISCOUNT" : "MENU_ITEM_HAS_HISTORY"
            });
        if (!success) return NotFound();
        return NoContent();
    }
}
