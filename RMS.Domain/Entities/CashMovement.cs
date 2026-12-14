namespace RMS.Domain.DEntities;

public enum CashMovementDirection { In, Out }

// Records manual cash additions (float top-up, petty cash received)
// and removals (banking run, expense payment) during a shift.
// Does NOT include POS sale payments — those are tracked via Payment.ShiftID.
public class CashMovement
{
    public int CashMovementID { get; set; }

    public int ShiftID { get; set; }
    public CashierShift Shift { get; set; } = null!;

    public int RecordedByStaffID { get; set; }
    public Staff RecordedByStaff { get; set; } = null!;

    public CashMovementDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
}
