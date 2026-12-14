using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

// error.Code values: VALIDATION_ERROR, CATEGORY_NAME_TAKEN, CATEGORY_NOT_FOUND,
// CATEGORY_NOT_FOUND_OR_INACTIVE, EXPENSE_NOT_FOUND, EXPENSE_ALREADY_VOIDED,
// EXPENSE_VOIDED, INVALID_PAYMENT_METHOD.
public interface IExpenseService
{
    Task<List<ExpenseCategoryDto>> GetCategoriesAsync();
    Task<(ExpenseCategoryDto? category, ErrorDto? error)> CreateCategoryAsync(
        CreateExpenseCategoryDto dto);
    Task<(ExpenseCategoryDto? category, ErrorDto? error)> UpdateCategoryAsync(
        int categoryID, UpdateExpenseCategoryDto dto);
    Task<(ExpenseCategoryDto? category, ErrorDto? error)> ToggleCategoryAsync(
        int categoryID);

    Task<List<ExpenseDto>> GetExpensesAsync(
        DateOnly? startDate, DateOnly? endDate, int? categoryID,
        bool includeVoided = false);
    Task<ExpenseDto?> GetExpenseByIdAsync(int expenseID);
    Task<(ExpenseDto? expense, ErrorDto? error)> CreateExpenseAsync(
        CreateExpenseDto dto, int staffID);
    Task<(ExpenseDto? expense, ErrorDto? error)> UpdateExpenseAsync(
        int expenseID, UpdateExpenseDto dto);
    Task<(ExpenseDto? expense, ErrorDto? error)> VoidExpenseAsync(
        int expenseID, string? reason, int staffID);

    Task<ExpenseSummaryDto> GetExpenseSummaryAsync(
        DateOnly startDate, DateOnly endDate, int? expenseCategoryID = null);
}
