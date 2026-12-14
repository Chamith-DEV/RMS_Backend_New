namespace RMS.Domain.DEntities;

public class Expense
{
    public int ExpenseID { get; set; }

    public int ExpenseCategoryID { get; set; }
    public ExpenseCategory ExpenseCategory { get; set; } = null!;

    public int CreatedByStaffID { get; set; }
    public Staff CreatedByStaff { get; set; } = null!;

    public decimal Amount { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;

    public string? Reference { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public bool IsVoided { get; set; } = false;
    public DateTime? VoidedAt { get; set; }
    public int? VoidedByStaffID { get; set; }
    public Staff? VoidedByStaff { get; set; }
    public string? VoidReason { get; set; }
}
