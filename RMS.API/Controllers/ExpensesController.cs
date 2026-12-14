using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = RoleNames.AdminOrCashier)]
public class ExpensesController : ControllerBase
{
    private readonly IExpenseService _expenseService;

    public ExpensesController(IExpenseService expenseService)
    {
        _expenseService = expenseService;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    // Expense / category "not found" is a 404; every other error is a 400. All bodies are {message, code}.
    private IActionResult Fail(ErrorDto error) =>
        error.Code is "EXPENSE_NOT_FOUND" or "CATEGORY_NOT_FOUND"
            ? NotFound(error)
            : BadRequest(error);

    // GET /api/expenses/categories
    [HttpGet("categories")]
    [ProducesResponseType<List<ExpenseCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCategories()
    {
        var categories = await _expenseService.GetCategoriesAsync();
        return Ok(categories);
    }

    // POST /api/expenses/categories
    [HttpPost("categories")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ExpenseCategoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateCategory(CreateExpenseCategoryDto dto)
    {
        var (category, error) = await _expenseService.CreateCategoryAsync(dto);
        if (error != null) return BadRequest(error);
        return Ok(category);
    }

    // PUT /api/expenses/categories/{id}   { "name": "...", "description": "..." }
    [HttpPut("categories/{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ExpenseCategoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateCategory(int id, UpdateExpenseCategoryDto dto)
    {
        var (category, error) = await _expenseService.UpdateCategoryAsync(id, dto);
        if (error != null) return Fail(error);
        return Ok(category);
    }

    // PATCH /api/expenses/categories/{id}/toggle
    [HttpPatch("categories/{id}/toggle")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ExpenseCategoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ToggleCategory(int id)
    {
        var (category, error) = await _expenseService.ToggleCategoryAsync(id);
        // Keeps its current status (400) for "not found"; only a code was added.
        if (error != null) return BadRequest(error);
        return Ok(category);
    }

    // GET /api/expenses?startDate=...&endDate=...&categoryID=...&includeVoided=false
    [HttpGet]
    [ProducesResponseType<List<ExpenseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExpenses(
        [FromQuery] DateOnly? startDate,
        [FromQuery] DateOnly? endDate,
        [FromQuery] int? categoryID,
        [FromQuery] bool includeVoided = false)
    {
        var expenses = await _expenseService.GetExpensesAsync(
            startDate, endDate, categoryID, includeVoided);
        return Ok(expenses);
    }

    // GET /api/expenses/{id}
    [HttpGet("{id}")]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var expense = await _expenseService.GetExpenseByIdAsync(id);
        if (expense == null)
            return NotFound(new ErrorDto { Message = "Expense not found.", Code = "EXPENSE_NOT_FOUND" });
        return Ok(expense);
    }

    // POST /api/expenses
    [HttpPost]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateExpenseDto dto)
    {
        var (expense, error) = await _expenseService.CreateExpenseAsync(
            dto, GetStaffID());
        if (error != null) return BadRequest(error);
        return CreatedAtAction(nameof(GetById),
            new { id = expense!.ExpenseID }, expense);
    }

    // PUT /api/expenses/{id}
    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, UpdateExpenseDto dto)
    {
        var (expense, error) = await _expenseService.UpdateExpenseAsync(id, dto);
        if (error != null) return Fail(error);
        return Ok(expense);
    }

    // PATCH /api/expenses/{id}/void
    [HttpPatch("{id}/void")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ExpenseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Void(int id, [FromBody] VoidExpenseDto dto)
    {
        var (expense, error) = await _expenseService.VoidExpenseAsync(
            id, dto?.Reason, GetStaffID());
        if (error != null) return Fail(error);
        return Ok(expense);
    }

    // GET /api/expenses/summary?startDate=...&endDate=...&expenseCategoryID=...
    [HttpGet("summary")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType<ExpenseSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSummary(
        [FromQuery] DateOnly startDate,
        [FromQuery] DateOnly endDate,
        [FromQuery] int? expenseCategoryID = null)
    {
        var summary = await _expenseService.GetExpenseSummaryAsync(
            startDate, endDate, expenseCategoryID);
        return Ok(summary);
    }
}
