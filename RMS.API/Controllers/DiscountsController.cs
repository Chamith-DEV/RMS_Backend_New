using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/discounts")]
[Authorize]
public class DiscountsController : ControllerBase
{
    private readonly IDiscountService _discountService;

    public DiscountsController(IDiscountService discountService)
    {
        _discountService = discountService;
    }

    // GET /api/discounts
    [HttpGet]
    [ProducesResponseType<List<DiscountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll()
    {
        var discounts = await _discountService.GetAllAsync();
        return Ok(discounts);
    }

    private IActionResult Fail(ErrorDto error) =>
        error.Code == "DISCOUNT_NOT_FOUND" ? NotFound(error) : BadRequest(error);

    // GET /api/discounts/{id}
    [HttpGet("{id:int}")]
    [ProducesResponseType<DiscountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var discount = await _discountService.GetByIdAsync(id);
        if (discount == null)
            return NotFound(new ErrorDto { Code = "DISCOUNT_NOT_FOUND", Message = "Discount not found." });
        return Ok(discount);
    }

    // POST /api/discounts
    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<DiscountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateDiscountDto dto)
    {
        var (discount, error) = await _discountService.CreateAsync(dto);
        if (error != null) return Fail(error);
        return Ok(discount);
    }

    // PUT /api/discounts/{id}
    [HttpPut("{id:int}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<DiscountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateDiscountDto dto)
    {
        var (discount, error) = await _discountService.UpdateAsync(id, dto);
        if (error != null) return Fail(error);
        return Ok(discount);
    }

    // PATCH /api/discounts/{id}/toggle-active
    [HttpPatch("{id:int}/toggle-active")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<DiscountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var (discount, error) = await _discountService.ToggleActiveAsync(id);
        if (error != null) return Fail(error);
        return Ok(discount);
    }

    // DELETE /api/discounts/{id}
    [HttpDelete("{id:int}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        var (success, error) = await _discountService.DeleteAsync(id);
        if (error != null) return Fail(error);
        return NoContent();
    }
}
