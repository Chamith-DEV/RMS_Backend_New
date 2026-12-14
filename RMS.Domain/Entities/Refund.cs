namespace RMS.Domain.DEntities;

// A refund is its own record, not just a status flip on Payment — this
// lets you refund PART of a payment (e.g. one bad dish) with its own
// reason and approver, while the original Payment row stays untouched
// as the historical record of what was actually charged.
public class Refund
{
    public int RefundID { get; set; }

    public int PaymentID { get; set; }
    public Payment Payment { get; set; } = null!;

    public decimal Amount { get; set; }
    public string? Reason { get; set; }

    public int ApprovedByStaffID { get; set; }
    public Staff ApprovedByStaff { get; set; } = null!;

    // The open shift of the approving staff at refund time, if any.
    // Null on legacy refunds and when staff has no open shift.
    public int? ShiftID { get; set; }
    public CashierShift? Shift { get; set; }

    public DateTime RefundDate { get; set; } = DateTime.UtcNow;
}

