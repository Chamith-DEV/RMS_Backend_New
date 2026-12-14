namespace RMS.Application.DTOs;

public class ExpenseCategoryDto
{
    public int ExpenseCategoryID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public int TotalExpenses { get; set; }
    public decimal TotalAmount { get; set; }
}

public class ExpenseDto
{
    public int ExpenseID { get; set; }
    public int ExpenseCategoryID { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public int CreatedByStaffID { get; set; }
    public string CreatedByStaffName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string? Reference { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public int? VoidedByStaffID { get; set; }
    public string? VoidedByStaffName { get; set; }
    public string? VoidReason { get; set; }
}

public class VoidExpenseDto
{
    public string? Reason { get; set; }
}

public class CreateExpenseCategoryDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class CreateExpenseDto
{
    public int ExpenseCategoryID { get; set; }
    public decimal Amount { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string? Reference { get; set; }
}

public class UpdateExpenseDto
{
    public int ExpenseCategoryID { get; set; }
    public decimal Amount { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string? Reference { get; set; }
}

public class ExpenseSummaryDto
{
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal TotalExpenses { get; set; }
    public int ExpenseCount { get; set; }
    public List<ExpenseByCategoryDto> ByCategory { get; set; } = new();
}

public class ExpenseByCategoryDto
{
    public string CategoryName { get; set; } = string.Empty;
    public int Count { get; set; }
    public decimal TotalAmount { get; set; }
}

public class UpdateExpenseCategoryDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}
