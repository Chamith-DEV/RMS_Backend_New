namespace RMS.Application.DTOs;

public class OpenShiftDto
{
    public decimal OpeningCash { get; set; }
    public string? Notes { get; set; }
}

public class CloseShiftDto
{
    public decimal ClosingCash { get; set; }
    public string? Notes { get; set; }

    // Required when ClosingCash differs from the expected cash.
    public string? DifferenceReason { get; set; }
}

public class ShiftClosePreviewDto
{
    public decimal ExpectedCash { get; set; }
    public decimal ClosingCash { get; set; }
    public decimal CashDifference { get; set; }
    public bool ReasonRequired { get; set; }
}

// One open shift, for the Admin's "Ongoing shifts" list.
public class OpenShiftSummaryDto
{
    public int ShiftID { get; set; }
    public int StaffID { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public DateTime OpenedAt { get; set; }
    public decimal OpeningCash { get; set; }
    public decimal TotalCashSales { get; set; }
    public decimal TotalCashIn { get; set; }
    public decimal TotalCashOut { get; set; }
    public decimal TotalCashRefunds { get; set; }
    // The same calculation as closing the shift now.
    public decimal ExpectedCashSoFar { get; set; }
}

public class RecordCashMovementDto
{
    public string Direction { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class CashMovementDto
{
    public int CashMovementID { get; set; }
    public int ShiftID { get; set; }
    public string Direction { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string RecordedByStaffName { get; set; } = string.Empty;
    public DateTime RecordedAt { get; set; }
}

public class CashierShiftDto
{
    public int ShiftID { get; set; }
    public int StaffID { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public decimal OpeningCash { get; set; }
    public decimal? ClosingCash { get; set; }
    public decimal? ExpectedCash { get; set; }
    public decimal? CashDifference { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? DifferenceReason { get; set; }

    public decimal TotalCashSales { get; set; }
    public decimal TotalCardSales { get; set; }
    public decimal TotalQRSales { get; set; }
    public decimal TotalSales { get; set; }
    public decimal TotalCashIn { get; set; }
    public decimal TotalCashOut { get; set; }
    public decimal TotalCashRefunds { get; set; }
    public decimal TotalRefunds { get; set; }

    public List<CashMovementDto> CashMovements { get; set; } = new();
}
