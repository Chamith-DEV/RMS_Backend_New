namespace RMS.Domain.DEntities;

public enum ShiftStatus { Open, Closed }

public class CashierShift
{
    public int ShiftID { get; set; }

    public int StaffID { get; set; }
    public Staff Staff { get; set; } = null!;

    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }

    // Who closed the shift. Usually StaffID, but an Admin may close any open shift.
    public int? ClosedByStaffID { get; set; }
    public Staff? ClosedByStaff { get; set; }

    public decimal OpeningCash { get; set; }
    public decimal? ClosingCash { get; set; }

    public decimal? ExpectedCash { get; set; }

    public decimal? CashDifference { get; set; }

    public ShiftStatus Status { get; set; } = ShiftStatus.Open;

    public string? Notes { get; set; }

    // Why ClosingCash differed from ExpectedCash; required at close when CashDifference != 0.
    public string? DifferenceReason { get; set; }

    public ICollection<CashMovement> CashMovements { get; set; }
        = new List<CashMovement>();

    public ICollection<Payment> Payments { get; set; }
        = new List<Payment>();

    public ICollection<Refund> Refunds { get; set; }
        = new List<Refund>();
}
