namespace RMS.Application.DTOs;

// ---------------------------------------------------------------
// SALES REPORTS
// ---------------------------------------------------------------

public class SalesSummaryDto
{
    public DateOnly Date { get; set; }
    public int OrderCount { get; set; }
    // Σ(Amount + DiscountAmount − TaxAmount) over Completed/Refunded payments paid in the range.
    // Before discounts, excl. tax, but INCLUDES the (untaxed) reservation fee; see GrossExFee.
    public decimal GrossRevenue { get; set; }
    public decimal TotalDiscount { get; set; }    // Σ Payment.DiscountAmount (item + order discounts, on the closing payment)
    public decimal TotalTax { get; set; }         // Σ Payment.TaxAmount
    public decimal NetRevenue { get; set; }       // Σ Payment.Amount: grand total collected, INCLUDING tax and reservation fee
    public decimal TotalRefunds { get; set; }     // sum of Refund.Amount with RefundDate in range
    public decimal NetRevenueAfterRefunds { get; set; }
    public decimal AverageOrderValue { get; set; }
    public int DineInCount { get; set; }
    public int TakeawayCount { get; set; }

    // ---- additive (see REPORTS_DEFINITIONS.md) ----
    /// <summary>Sum of Payment.ReservationFee. Untaxed. It is INCLUDED in GrossRevenue and NetRevenue.</summary>
    public decimal ReservationFeeTotal { get; set; }
    /// <summary>GrossRevenue minus ReservationFeeTotal (food and drink only, before discounts, excl. tax).</summary>
    public decimal GrossExFee { get; set; }
    /// <summary>Payment rows per method (count and amount), largest amount first.</summary>
    public List<SalesByPaymentMethodDto> ByPaymentMethod { get; set; } = new();
}

public class SalesTrendPointDto
{
    public DateOnly Date { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal TotalRefunds { get; set; }
    public decimal NetRevenueAfterRefunds { get; set; }
    public int OrderCount { get; set; }
}

// Shared financial summary fields for weekly / monthly / yearly DTOs.
public class SalesPeriodSummary
{
    public int OrderCount { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal TotalDiscount { get; set; }
    public decimal TotalTax { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal TotalRefunds { get; set; }
    public decimal NetRevenueAfterRefunds { get; set; }
    public decimal AverageOrderValue { get; set; }
    public int DineInCount { get; set; }
    public int TakeawayCount { get; set; }

    // ---- additive (same definitions as SalesSummaryDto) ----
    public decimal ReservationFeeTotal { get; set; }
    public decimal GrossExFee { get; set; }
    public List<SalesByPaymentMethodDto> ByPaymentMethod { get; set; } = new();
}

/// <summary>One business day inside a weekly/monthly report: the trend point plus the full set of figures.</summary>
public class PeriodDayDto : SalesTrendPointDto
{
    public decimal GrossRevenue { get; set; }
    public decimal TotalDiscount { get; set; }
    public decimal TotalTax { get; set; }
    public decimal ReservationFeeTotal { get; set; }
    public decimal GrossExFee { get; set; }
    public decimal AverageOrderValue { get; set; }
}

public class WeeklySalesDto : SalesPeriodSummary
{
    public int Year { get; set; }
    public int Week { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    /// <summary>Days with a payment or a refund. A refund-only day has OrderCount 0, zero sales and a negative NetRevenueAfterRefunds. Rows add up to the period totals.</summary>
    public List<PeriodDayDto> DailyBreakdown { get; set; } = new();
}

public class MonthlySalesDto : SalesPeriodSummary
{
    public int Year { get; set; }
    public int Month { get; set; }
    /// <summary>Days with a payment or a refund. A refund-only day has OrderCount 0, zero sales and a negative NetRevenueAfterRefunds. Rows add up to the period totals.</summary>
    public List<PeriodDayDto> DailyBreakdown { get; set; } = new();
}

public class MonthlyBreakdownDto
{
    public int Month { get; set; }
    public int OrderCount { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal TotalDiscount { get; set; }
    public decimal TotalTax { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal TotalRefunds { get; set; }
    public decimal NetRevenueAfterRefunds { get; set; }

    // ---- additive ----
    public decimal ReservationFeeTotal { get; set; }
    public decimal GrossExFee { get; set; }
    public decimal AverageOrderValue { get; set; }
}

public class YearlySalesDto : SalesPeriodSummary
{
    public int Year { get; set; }
    public List<MonthlyBreakdownDto> MonthlyBreakdown { get; set; } = new();
}

// ---------------------------------------------------------------
// TRANSACTIONS — one row per closed order / invoice
// ---------------------------------------------------------------

public class TransactionPaymentDto
{
    public int PaymentID { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
}

public class TransactionRowDto
{
    public int OrderID { get; set; }
    public int DailyOrderNumber { get; set; }
    public DateOnly OrderBusinessDate { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string OrderType { get; set; } = string.Empty;
    public string? TableNumber { get; set; }
    public string? CustomerName { get; set; }
    public string? ProcessedByStaffName { get; set; }
    public DateTime? PaymentDate { get; set; }
    // Billing columns — from Order snapshot; fallback to payment data on legacy orders.
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }   // item-level + order-level discounts
    public decimal TaxAmount { get; set; }
    public decimal ReservationFee { get; set; }
    public decimal NetAmount { get; set; }         // grand total (Subtotal - Discount + Tax + Fee)
    public string PaymentMethod { get; set; } = string.Empty;  // "Cash"/"Card"/"QR" or "Split"
    public List<TransactionPaymentDto> Payments { get; set; } = new();
    public decimal TotalRefunded { get; set; }
}

// ---------------------------------------------------------------
// SALES BY PAYMENT METHOD
// ---------------------------------------------------------------

public class SalesByPaymentMethodDto
{
    public string PaymentMethod { get; set; } = string.Empty;
    public int Count { get; set; }
    public decimal TotalAmount { get; set; }
}

// ---------------------------------------------------------------
// SALES BY CATEGORY / ITEMS
// ---------------------------------------------------------------

public class SalesByCategoryDto
{
    public string CategoryName { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public int QuantitySold { get; set; }
}

public class BestSellingItemDto
{
    public int MenuItemID { get; set; }
    public string MenuItemName { get; set; } = string.Empty;
    public int QuantitySold { get; set; }
    public decimal Revenue { get; set; }
}

// ---------------------------------------------------------------
// STAFF PERFORMANCE
// ---------------------------------------------------------------

public class StaffSalesPerformanceDto
{
    public int StaffID { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public int OrderCount { get; set; }
    public decimal TotalRevenue { get; set; }
}

// ---------------------------------------------------------------
// DISCOUNT / REFUND / VOID REPORTS
// ---------------------------------------------------------------

// One discount, over the orders fully paid in the period.
public class DiscountsGivenReportDto
{
    public int DiscountID { get; set; }           // 0: charged, but no record says which discount
    public string DiscountName { get; set; } = string.Empty;
    public string DiscountCategory { get; set; } = string.Empty;
    public int TimesUsed { get; set; }            // OrderUses + ItemUses
    public int OrderUses { get; set; }            // applied to a whole order
    public int ItemUses { get; set; }             // applied to a single order line
    public decimal TotalAmountGiven { get; set; }
}

public class RefundReportItemDto
{
    public int RefundID { get; set; }
    public int PaymentID { get; set; }
    public int OrderID { get; set; }
    public decimal Amount { get; set; }
    public string? Reason { get; set; }
    public string ApprovedByStaffName { get; set; } = string.Empty;
    public DateTime RefundDate { get; set; }
}

public class VoidReportItemDto
{
    public int OrderItemID { get; set; }
    public int OrderID { get; set; }
    public string MenuItemName { get; set; } = string.Empty;
    public decimal LostValue { get; set; }
    public string? VoidReason { get; set; }
    public string VoidedByStaffName { get; set; } = string.Empty;
    public DateTime VoidedAt { get; set; }
}

// ---------------------------------------------------------------
// KITCHEN REPORTS
// ---------------------------------------------------------------

public class KitchenTimingReportDto
{
    public string Station { get; set; } = string.Empty;
    public int TicketCount { get; set; }
    public double AvgAcceptMinutes { get; set; }  // SentAt -> AcceptedAt
    public double AvgPrepMinutes { get; set; }     // AcceptedAt -> ReadyAt
    public double AvgTotalMinutes { get; set; }    // SentAt -> ReadyAt
}

// ---------------------------------------------------------------
// RESERVATION REPORTS
// ---------------------------------------------------------------

public class ReservationStatsDto
{
    public int TotalReservations { get; set; }
    public int Confirmed { get; set; }
    public int CheckedIn { get; set; }
    public int NoShow { get; set; }
    public int Cancelled { get; set; }
    public double NoShowRate { get; set; } // percentage
}

// ---------------------------------------------------------------
// DASHBOARD — one call for the admin landing page
// ---------------------------------------------------------------

public class DashboardDto
{
    public SalesSummaryDto TodaySales { get; set; } = null!;
    public int LowStockItemCount { get; set; }
    public int TodaysReservationCount { get; set; }
    public int ActiveKitchenTickets { get; set; }
    public int OccupiedTables { get; set; }
    public int TotalTables { get; set; }
}
