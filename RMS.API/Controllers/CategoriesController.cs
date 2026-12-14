using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CategoriesController : ControllerBase
{
    private readonly IMenuService _menuService;

    public CategoriesController(IMenuService menuService)
    {
        _menuService = menuService;
    }

    [HttpGet]
    [ProducesResponseType<List<MenuCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll() =>
        Ok(await _menuService.GetAllCategoriesAsync());

    [HttpGet("{id}")]
    [ProducesResponseType<MenuCategoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var cat = await _menuService.GetCategoryByIdAsync(id);
        if (cat == null) return NotFound();
        return Ok(cat);
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<MenuCategoryDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateMenuCategoryDto dto)
    {
        var cat = await _menuService.CreateCategoryAsync(dto);
        return CreatedAtAction(nameof(GetById), new { id = cat.CategoryID }, cat);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<MenuCategoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, UpdateMenuCategoryDto dto)
    {
        var cat = await _menuService.UpdateCategoryAsync(id, dto);
        if (cat == null) return NotFound();
        return Ok(cat);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        var (success, error) = await _menuService.DeleteCategoryAsync(id);
        if (error != null)
            return BadRequest(new ErrorDto { Message = error, Code = "CATEGORY_HAS_ITEMS" });
        if (!success) return NotFound();
        return NoContent();
    }
}
