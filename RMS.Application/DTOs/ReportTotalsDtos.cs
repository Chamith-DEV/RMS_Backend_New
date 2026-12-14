namespace RMS.Application.DTOs;

// ===============================================================
// "with-totals" envelopes: { items, totals }.
// items are exactly what the plain route returns (void items add one field);
// totals are the sums the frontend used to compute itself.
// Definitions: REPORTS_DEFINITIONS.md.
// ===============================================================

public class SalesTrendTotalsDto
{
    public int DayCount { get; set; }                 // days listed (with a payment or a refund)
    public int OrderCount { get; set; }               // Σ daily order counts (an order paid on two days counts twice)
    public decimal NetRevenue { get; set; }
    public decimal TotalRefunds { get; set; }
    public decimal NetRevenueAfterRefunds { get; set; }
    public DateOnly? PeakDate { get; set; }           // day with the highest NetRevenue (null when empty)
    public decimal PeakNetRevenue { get; set; }
}
public class SalesTrendWithTotalsDto
{
    public List<SalesTrendPointDto> Items { get; set; } = new();
    public SalesTrendTotalsDto Totals { get; set; } = new();
}

public class PaymentMethodTotalsDto
{
    public int Count { get; set; }                    // Σ payment rows
    public decimal TotalAmount { get; set; }
    public decimal MaxAmount { get; set; }            // largest single method total
}
public class PaymentMethodWithTotalsDto
{
    public List<SalesByPaymentMethodDto> Items { get; set; } = new();
    public PaymentMethodTotalsDto Totals { get; set; } = new();
}

public class CategoryTotalsDto
{
    public int CategoryCount { get; set; }
    public decimal Revenue { get; set; }              // Σ line revenue (ignores order-level discounts and tax)
    public int QuantitySold { get; set; }
    public decimal MaxRevenue { get; set; }
}
public class CategoryWithTotalsDto
{
    public List<SalesByCategoryDto> Items { get; set; } = new();
    public CategoryTotalsDto Totals { get; set; } = new();
}

public class ItemsTotalsDto
{
    public int ItemsShown { get; set; }
    public int QuantitySold { get; set; }             // Σ over the items shown (topN / bottomN)
    public decimal Revenue { get; set; }              // Σ over the items shown
    public int MaxQuantitySold { get; set; }          // largest QuantitySold among items shown
    public int RangeDistinctItems { get; set; }       // every item sold in the range, not only those shown
    public int RangeQuantitySold { get; set; }
    public decimal RangeRevenue { get; set; }
}
public class ItemsWithTotalsDto
{
    public List<BestSellingItemDto> Items { get; set; } = new();
    public ItemsTotalsDto Totals { get; set; } = new();
}

public class StaffTotalsDto
{
    public int StaffCount { get; set; }
    public int OrderCount { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TopRevenue { get; set; }
}
public class StaffWithTotalsDto
{
    public List<StaffSalesPerformanceDto> Items { get; set; } = new();
    public StaffTotalsDto Totals { get; set; } = new();
}

public class DiscountsTotalsDto
{
    public int TimesUsed { get; set; }
    public decimal TotalAmountGiven { get; set; }
    public decimal MaxAmountGiven { get; set; }
}
public class DiscountsWithTotalsDto
{
    public List<DiscountsGivenReportDto> Items { get; set; } = new();
    public DiscountsTotalsDto Totals { get; set; } = new();
}

public class RefundsTotalsDto
{
    public int Count { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal LargestRefund { get; set; }
}
public class RefundsWithTotalsDto
{
    public List<RefundReportItemDto> Items { get; set; } = new();
    public RefundsTotalsDto Totals { get; set; } = new();
}

public class VoidReportItemExDto : VoidReportItemDto
{
    /// <summary>(UnitPrice + Σ modifier PriceAtOrder × Quantity) × Quantity. LostValue ignores modifiers.</summary>
    public decimal LostValueWithModifiers { get; set; }
}
public class VoidsTotalsDto
{
    public int Count { get; set; }
    public decimal TotalLostValue { get; set; }                 // Σ LostValue (unchanged definition)
    public decimal TotalLostValueWithModifiers { get; set; }
    public decimal LargestLostValue { get; set; }
}
public class VoidsWithTotalsDto
{
    public List<VoidReportItemExDto> Items { get; set; } = new();
    public VoidsTotalsDto Totals { get; set; } = new();
}

public class KitchenTimingTotalsDto
{
    public int StationCount { get; set; }
    public int TicketCount { get; set; }
    public double AvgAcceptMinutes { get; set; }      // ticket-weighted across stations
    public double AvgPrepMinutes { get; set; }
    public double AvgTotalMinutes { get; set; }
    public string? SlowestStation { get; set; }       // highest AvgTotalMinutes
    public double MaxAvgTotalMinutes { get; set; }
}
public class KitchenTimingWithTotalsDto
{
    public List<KitchenTimingReportDto> Items { get; set; } = new();
    public KitchenTimingTotalsDto Totals { get; set; } = new();
}

// ===============================================================
// TRANSACTIONS (paged)
// ===============================================================

public class TransactionsTotalsDto
{
    public int OrderCount { get; set; }               // all orders matching the filters, not only this page
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ReservationFee { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TotalRefunded { get; set; }
}

public class TransactionsPageDto
{
    public List<TransactionRowDto> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
    public TransactionsTotalsDto Totals { get; set; } = new();
}

public class TransactionQueryDto
{
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string? PaymentMethod { get; set; }        // Cash | Card | QR
    public int? StaffId { get; set; }                 // staff who took the final payment
    public string? OrderType { get; set; }            // DineIn | Takeaway
    public string? InvoiceNumber { get; set; }
    public bool InvoiceExact { get; set; }            // false = contains
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
