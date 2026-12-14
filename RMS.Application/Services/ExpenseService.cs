using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class ExpenseService : IExpenseService
{
    private readonly RMSDbContext _db;
    private readonly IAuditService _audit;

    public ExpenseService(RMSDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    // Limits are enforced here (columns are nvarchar(max)) and only on create/update,
    // so existing longer rows still load.
    private const int MaxDescription = 500;
    private const int MaxReference = 100;
    private const int MaxCategoryName = 100;
    private const int MaxCategoryDescription = 250;
    private const int MaxVoidReason = 500;
    private const decimal MaxAmount = 99_999_999.99m; // decimal(10,2)

    private static readonly string[] PaymentMethods = { "Cash", "Card", "Bank Transfer", "Other" };

    private static ErrorDto Err(string code, string message) =>
        new() { Code = code, Message = message };

    private static ErrorDto ExpenseNotFound() =>
        Err("EXPENSE_NOT_FOUND", "Expense not found.");

    private static ErrorDto CategoryNotFoundOrInactive() =>
        Err("CATEGORY_NOT_FOUND_OR_INACTIVE", "Expense category not found or inactive.");

    // Case-insensitive; "BankTransfer" is accepted as an alias. Returns the canonical spelling.
    private static string? CanonicalPaymentMethod(string method)
    {
        var m = method.Trim();
        if (m.Equals("BankTransfer", StringComparison.OrdinalIgnoreCase)) return "Bank Transfer";
        return PaymentMethods.FirstOrDefault(p => p.Equals(m, StringComparison.OrdinalIgnoreCase));
    }

    // Shared by create and update. Keeps the original check order and messages first.
    private static ErrorDto? ValidateExpenseInput(
        decimal amount, string? description, string? paymentMethod, string? reference,
        out string cleanDescription, out string canonicalMethod, out string? cleanReference)
    {
        cleanDescription = description?.Trim() ?? string.Empty;
        canonicalMethod = string.Empty;
        cleanReference = reference?.Trim();

        if (amount <= 0)
            return Err("VALIDATION_ERROR", "Expense amount must be greater than zero.");
        if (string.IsNullOrWhiteSpace(description))
            return Err("VALIDATION_ERROR", "Description is required.");
        if (string.IsNullOrWhiteSpace(paymentMethod))
            return Err("VALIDATION_ERROR", "Payment method is required.");

        if (decimal.Round(amount, 2) != amount)
            return Err("VALIDATION_ERROR", "Expense amount can have at most 2 decimal places.");
        if (amount > MaxAmount)
            return Err("VALIDATION_ERROR", "Expense amount is too large.");
        if (cleanDescription.Length > MaxDescription)
            return Err("VALIDATION_ERROR", $"Description must be at most {MaxDescription} characters.");
        if (cleanReference is { Length: > MaxReference })
            return Err("VALIDATION_ERROR", $"Reference must be at most {MaxReference} characters.");

        var canonical = CanonicalPaymentMethod(paymentMethod);
        if (canonical == null)
            return Err("INVALID_PAYMENT_METHOD",
                $"Payment method must be one of: {string.Join(", ", PaymentMethods)}.");

        canonicalMethod = canonical;
        return null;
    }

    private static ExpenseCategoryDto MapCategory(ExpenseCategory c) => new()
    {
        ExpenseCategoryID = c.ExpenseCategoryID,
        Name = c.Name,
        Description = c.Description,
        IsActive = c.IsActive,
        TotalExpenses = c.Expenses.Count(e => !e.IsVoided),
        TotalAmount = c.Expenses.Where(e => !e.IsVoided).Sum(e => e.Amount)
    };

    public async Task<List<ExpenseCategoryDto>> GetCategoriesAsync()
    {
        var categories = await _db.ExpenseCategories
            .Include(ec => ec.Expenses)
            .OrderBy(ec => ec.Name)
            .ToListAsync();

        return categories.Select(ec => new ExpenseCategoryDto
        {
            ExpenseCategoryID = ec.ExpenseCategoryID,
            Name = ec.Name,
            Description = ec.Description,
            IsActive = ec.IsActive,
            TotalExpenses = ec.Expenses.Count(e => !e.IsVoided),
            TotalAmount = ec.Expenses.Where(e => !e.IsVoided).Sum(e => e.Amount)
        }).ToList();
    }

    private static ErrorDto? ValidateCategoryInput(
        string? name, string? description, out string cleanName, out string? cleanDescription)
    {
        cleanName = name?.Trim() ?? string.Empty;
        cleanDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

        if (cleanName.Length == 0)
            return Err("VALIDATION_ERROR", "Category name is required.");
        if (cleanName.Length > MaxCategoryName)
            return Err("VALIDATION_ERROR", $"Category name must be at most {MaxCategoryName} characters.");
        if (cleanDescription is { Length: > MaxCategoryDescription })
            return Err("VALIDATION_ERROR",
                $"Category description must be at most {MaxCategoryDescription} characters.");
        return null;
    }

    public async Task<(ExpenseCategoryDto? category, ErrorDto? error)>
        CreateCategoryAsync(CreateExpenseCategoryDto dto)
    {
        var invalid = ValidateCategoryInput(dto.Name, dto.Description, out var name, out var description);
        if (invalid != null) return (null, invalid);

        var lower = name.ToLower();
        var nameExists = await _db.ExpenseCategories
            .AnyAsync(ec => ec.Name.ToLower() == lower);

        if (nameExists)
            return (null, Err("CATEGORY_NAME_TAKEN",
                "An expense category with this name already exists."));

        var category = new ExpenseCategory
        {
            Name = name,
            Description = description,
            IsActive = true
        };

        _db.ExpenseCategories.Add(category);
        await _db.SaveChangesAsync();

        return (MapCategory(category), null);
    }

    // Known minor limitation: there is no unique index on the name, so two simultaneous
    // creates/renames to the same name could both pass the check.
    public async Task<(ExpenseCategoryDto? category, ErrorDto? error)>
        UpdateCategoryAsync(int categoryID, UpdateExpenseCategoryDto dto)
    {
        var category = await _db.ExpenseCategories
            .Include(ec => ec.Expenses)
            .FirstOrDefaultAsync(ec => ec.ExpenseCategoryID == categoryID);

        if (category == null)
            return (null, Err("CATEGORY_NOT_FOUND", "Expense category not found."));

        var invalid = ValidateCategoryInput(dto.Name, dto.Description, out var name, out var description);
        if (invalid != null) return (null, invalid);

        var lower = name.ToLower();
        var nameExists = await _db.ExpenseCategories
            .AnyAsync(ec => ec.ExpenseCategoryID != categoryID && ec.Name.ToLower() == lower);

        if (nameExists)
            return (null, Err("CATEGORY_NAME_TAKEN",
                "An expense category with this name already exists."));

        category.Name = name;
        category.Description = description;
        await _db.SaveChangesAsync();

        return (MapCategory(category), null);
    }

    public async Task<(ExpenseCategoryDto? category, ErrorDto? error)>
        ToggleCategoryAsync(int categoryID)
    {
        var category = await _db.ExpenseCategories
            .Include(ec => ec.Expenses)
            .FirstOrDefaultAsync(ec => ec.ExpenseCategoryID == categoryID);

        if (category == null)
            return (null, Err("CATEGORY_NOT_FOUND", "Expense category not found."));

        category.IsActive = !category.IsActive;
        await _db.SaveChangesAsync();

        return (MapCategory(category), null);
    }

    public async Task<List<ExpenseDto>> GetExpensesAsync(
        DateOnly? startDate, DateOnly? endDate, int? categoryID,
        bool includeVoided = false)
    {
        var query = _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .Include(e => e.VoidedByStaff)
            .AsQueryable();

        if (!includeVoided)
            query = query.Where(e => !e.IsVoided);

        if (startDate.HasValue)
            query = query.Where(e => e.ExpenseDate >= startDate.Value);

        if (endDate.HasValue)
            query = query.Where(e => e.ExpenseDate <= endDate.Value);

        if (categoryID.HasValue)
            query = query.Where(e => e.ExpenseCategoryID == categoryID.Value);

        return await query
            .OrderByDescending(e => e.ExpenseDate)
            .ThenByDescending(e => e.CreatedAt)
            .Select(e => MapToDto(e))
            .ToListAsync();
    }

    public async Task<ExpenseDto?> GetExpenseByIdAsync(int expenseID)
    {
        var expense = await _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .Include(e => e.VoidedByStaff)
            .FirstOrDefaultAsync(e => e.ExpenseID == expenseID);

        return expense == null ? null : MapToDto(expense);
    }

    public async Task<(ExpenseDto? expense, ErrorDto? error)> CreateExpenseAsync(
        CreateExpenseDto dto, int staffID)
    {
        var invalid = ValidateExpenseInput(dto.Amount, dto.Description, dto.PaymentMethod, dto.Reference,
            out var description, out var paymentMethod, out var reference);
        if (invalid != null) return (null, invalid);

        var category = await _db.ExpenseCategories.FindAsync(dto.ExpenseCategoryID);
        if (category == null || !category.IsActive)
            return (null, CategoryNotFoundOrInactive());

        var expense = new Expense
        {
            ExpenseCategoryID = dto.ExpenseCategoryID,
            CreatedByStaffID = staffID,
            Amount = dto.Amount,
            ExpenseDate = dto.ExpenseDate,
            Description = description,
            PaymentMethod = paymentMethod,
            Reference = reference,
            CreatedAt = DateTime.UtcNow
        };

        _db.Expenses.Add(expense);

        // The audit row needs the new ExpenseID: save, record, save again, in one transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await _db.SaveChangesAsync();
        _audit.Record(new AuditEntry(AuditActions.ExpenseCreated, "Expense", expense.ExpenseID,
            $"Expense of {AuditEntry.Money(expense.Amount)} recorded under {category.Name}")
        {
            Details = AuditEntry.D(("amount", expense.Amount), ("category", category.Name),
                ("paymentMethod", expense.PaymentMethod), ("expenseDate", expense.ExpenseDate.ToString("yyyy-MM-dd")))
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        var loaded = await _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .Include(e => e.VoidedByStaff)
            .FirstAsync(e => e.ExpenseID == expense.ExpenseID);

        return (MapToDto(loaded), null);
    }

    public async Task<(ExpenseDto? expense, ErrorDto? error)> UpdateExpenseAsync(
        int expenseID, UpdateExpenseDto dto)
    {
        var expense = await _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .FirstOrDefaultAsync(e => e.ExpenseID == expenseID);

        if (expense == null)
            return (null, ExpenseNotFound());

        if (expense.IsVoided)
            return (null, new ErrorDto
            {
                Message = "A voided expense cannot be edited.",
                Code = "EXPENSE_VOIDED"
            });

        var invalid = ValidateExpenseInput(dto.Amount, dto.Description, dto.PaymentMethod, dto.Reference,
            out var description, out var paymentMethod, out var reference);
        if (invalid != null) return (null, invalid);

        var category = await _db.ExpenseCategories.FindAsync(dto.ExpenseCategoryID);
        if (category == null || !category.IsActive)
            return (null, CategoryNotFoundOrInactive());

        var oldAmount = expense.Amount;
        var oldCategory = expense.ExpenseCategory.Name;
        var oldMethod = expense.PaymentMethod;
        var oldDate = expense.ExpenseDate;

        expense.ExpenseCategoryID = dto.ExpenseCategoryID;
        expense.Amount = dto.Amount;
        expense.ExpenseDate = dto.ExpenseDate;
        expense.Description = description;
        expense.PaymentMethod = paymentMethod;
        expense.Reference = reference;
        expense.UpdatedAt = DateTime.UtcNow;

        _audit.Record(new AuditEntry(AuditActions.ExpenseUpdated, "Expense", expenseID,
            $"Expense #{expenseID} edited: amount {AuditEntry.Money(oldAmount)} to {AuditEntry.Money(dto.Amount)}, " +
            $"category {oldCategory} to {category.Name}")
        {
            Details = AuditEntry.D(
                ("amount", new { before = oldAmount, after = dto.Amount }),
                ("category", new { before = oldCategory, after = category.Name }),
                ("paymentMethod", new { before = oldMethod, after = paymentMethod }),
                ("expenseDate", new { before = oldDate.ToString("yyyy-MM-dd"), after = dto.ExpenseDate.ToString("yyyy-MM-dd") }))
        });
        await _db.SaveChangesAsync();

        var loaded = await _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .Include(e => e.VoidedByStaff)
            .FirstAsync(e => e.ExpenseID == expenseID);

        return (MapToDto(loaded), null);
    }

    public async Task<(ExpenseDto? expense, ErrorDto? error)> VoidExpenseAsync(
        int expenseID, string? reason, int staffID)
    {
        var expense = await _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .Include(e => e.VoidedByStaff)
            .FirstOrDefaultAsync(e => e.ExpenseID == expenseID);

        if (expense == null)
            return (null, ExpenseNotFound());

        if (expense.IsVoided)
            return (null, Err("EXPENSE_ALREADY_VOIDED", "This expense has already been voided."));

        // The reason is stored exactly as sent; only its length is checked.
        if (reason != null && reason.Trim().Length > MaxVoidReason)
            return (null, Err("VALIDATION_ERROR",
                $"Void reason must be at most {MaxVoidReason} characters."));

        expense.IsVoided = true;
        expense.VoidedAt = DateTime.UtcNow;
        expense.VoidedByStaffID = staffID;
        expense.VoidReason = reason;

        _audit.Record(new AuditEntry(AuditActions.ExpenseVoided, "Expense", expenseID,
            $"Voided expense #{expenseID} of {AuditEntry.Money(expense.Amount)} ({expense.ExpenseCategory.Name})" +
            (string.IsNullOrWhiteSpace(reason) ? "" : $": {reason.Trim()}"))
        {
            Details = AuditEntry.D(("amount", expense.Amount), ("category", expense.ExpenseCategory.Name),
                ("reason", reason?.Trim()))
        });
        await _db.SaveChangesAsync();

        var loaded = await _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Include(e => e.CreatedByStaff)
            .Include(e => e.VoidedByStaff)
            .FirstAsync(e => e.ExpenseID == expenseID);

        return (MapToDto(loaded), null);
    }

    public async Task<ExpenseSummaryDto> GetExpenseSummaryAsync(
        DateOnly startDate, DateOnly endDate, int? expenseCategoryID = null)
    {
        var query = _db.Expenses
            .Include(e => e.ExpenseCategory)
            .Where(e => !e.IsVoided && e.ExpenseDate >= startDate && e.ExpenseDate <= endDate);

        if (expenseCategoryID.HasValue)
            query = query.Where(e => e.ExpenseCategoryID == expenseCategoryID.Value);

        var expenses = await query.ToListAsync();

        var byCategory = expenses
            .GroupBy(e => e.ExpenseCategory.Name)
            .Select(g => new ExpenseByCategoryDto
            {
                CategoryName = g.Key,
                Count = g.Count(),
                TotalAmount = g.Sum(e => e.Amount)
            })
            .OrderByDescending(g => g.TotalAmount)
            .ToList();

        return new ExpenseSummaryDto
        {
            StartDate = startDate,
            EndDate = endDate,
            TotalExpenses = expenses.Sum(e => e.Amount),
            ExpenseCount = expenses.Count,
            ByCategory = byCategory
        };
    }

    private static ExpenseDto MapToDto(Expense e) => new()
    {
        ExpenseID = e.ExpenseID,
        ExpenseCategoryID = e.ExpenseCategoryID,
        CategoryName = e.ExpenseCategory.Name,
        CreatedByStaffID = e.CreatedByStaffID,
        CreatedByStaffName = e.CreatedByStaff.Name,
        Amount = e.Amount,
        ExpenseDate = e.ExpenseDate,
        Description = e.Description,
        PaymentMethod = e.PaymentMethod,
        Reference = e.Reference,
        CreatedAt = e.CreatedAt,
        UpdatedAt = e.UpdatedAt,
        IsVoided = e.IsVoided,
        VoidedAt = e.VoidedAt,
        VoidedByStaffID = e.VoidedByStaffID,
        VoidedByStaffName = e.VoidedByStaff?.Name,
        VoidReason = e.VoidReason
    };
}
