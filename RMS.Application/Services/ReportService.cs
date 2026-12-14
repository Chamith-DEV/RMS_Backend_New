using System.Globalization;
using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public partial class ReportService : IReportService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;

    public ReportService(RMSDbContext db, IBusinessClock clock)
    {
        _db = db;
        _clock = clock;
    }

    // ---------------------------------------------------------------
    // SHARED HELPERS
    // ---------------------------------------------------------------

    // ONE query for payments (Completed + Refunded) in a UTC range,
    // ONE query for refunds, ONE query to identify dine-in order IDs.
    // Used by weekly/monthly/yearly so they never do N queries for N days.
    private async Task<(List<Payment> payments, List<Refund> refunds, HashSet<int> dineInIds)>
        LoadPeriodDataAsync(DateTime startUtc, DateTime endExclusiveUtc)
    {
        // Narrow, untracked projections: only the columns the report reads.
        // 3 queries in total, whatever the length of the period.
        var payments = await _db.Payments
            .AsNoTracking()
            .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                         p.PaymentStatus == PaymentStatus.Refunded)
                     && p.PaymentDate >= startUtc
                     && p.PaymentDate < endExclusiveUtc)
            .Select(p => new Payment
            {
                OrderID = p.OrderID,
                Amount = p.Amount,
                TaxAmount = p.TaxAmount,
                DiscountAmount = p.DiscountAmount,
                ReservationFee = p.ReservationFee,
                PaymentMethod = p.PaymentMethod,
                PaymentDate = p.PaymentDate
            })
            .ToListAsync();

        var refunds = await _db.Refunds
            .AsNoTracking()
            .Where(r => r.RefundDate >= startUtc && r.RefundDate < endExclusiveUtc)
            .Select(r => new Refund { Amount = r.Amount, RefundDate = r.RefundDate })
            .ToListAsync();

        // Sub-query on the same payment range (no giant IN list of order ids).
        var dineInIds = (await _db.DineInOrders
            .AsNoTracking()
            .Where(d => _db.Payments.Any(p =>
                p.OrderID == d.OrderID
                && (p.PaymentStatus == PaymentStatus.Completed || p.PaymentStatus == PaymentStatus.Refunded)
                && p.PaymentDate >= startUtc && p.PaymentDate < endExclusiveUtc))
            .Select(d => d.OrderID)
            .ToListAsync())
            .ToHashSet();

        return (payments, refunds, dineInIds);
    }

    // Payment rows grouped by method (count and amount), largest amount first. Same rule as sales/by-payment-method.
    private static List<SalesByPaymentMethodDto> ByMethod(IEnumerable<Payment> payments) =>
        payments
            .GroupBy(p => p.PaymentMethod)
            .Select(g => new SalesByPaymentMethodDto
            {
                PaymentMethod = g.Key.ToString(),
                Count = g.Count(),
                TotalAmount = g.Sum(p => p.Amount)
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToList();

    // Days (weekly/monthly) with the full set of figures. Same day grouping and refund rule as BuildDailyBreakdown.
    private List<PeriodDayDto> BuildPeriodDays(List<Payment> payments, List<Refund> refunds)
    {
        var refundsByDay = refunds
            .GroupBy(r => _clock.ToBusinessDate(r.RefundDate))
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));

        var rows = payments
            .GroupBy(p => _clock.ToBusinessDate(p.PaymentDate))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var day = g.ToList();
                var orders = day.Select(p => p.OrderID).Distinct().Count();
                var net = day.Sum(p => p.Amount);
                var gross = day.Sum(p => p.Amount + p.DiscountAmount - p.TaxAmount);
                var fee = day.Sum(p => p.ReservationFee);
                refundsByDay.TryGetValue(g.Key, out var dayRefunds);
                return new PeriodDayDto
                {
                    Date = g.Key,
                    NetRevenue = net,
                    TotalRefunds = dayRefunds,
                    NetRevenueAfterRefunds = net - dayRefunds,
                    OrderCount = orders,
                    GrossRevenue = gross,
                    TotalDiscount = day.Sum(p => p.DiscountAmount),
                    TotalTax = day.Sum(p => p.TaxAmount),
                    ReservationFeeTotal = fee,
                    GrossExFee = gross - fee,
                    AverageOrderValue = orders > 0 ? net / orders : 0
                };
            })
            .ToList();

        // Refund-only days: added with zero sales so the rows' refunds add up to the period total.
        var have = rows.Select(r => r.Date).ToHashSet();
        foreach (var kv in refundsByDay.Where(kv => !have.Contains(kv.Key)))
            rows.Add(new PeriodDayDto
            {
                Date = kv.Key, TotalRefunds = kv.Value, NetRevenueAfterRefunds = -kv.Value
            });
        return rows.OrderBy(r => r.Date).ToList();
    }

    // Fills the shared summary fields on any SalesPeriodSummary subclass.
    private static void FillSummary(
        SalesPeriodSummary s,
        List<Payment> payments,
        List<Refund> refunds,
        HashSet<int> dineInIds)
    {
        var orderIds = payments.Select(p => p.OrderID).Distinct().ToList();
        var netRevenue = payments.Sum(p => p.Amount);
        var totalRefunds = refunds.Sum(r => r.Amount);

        s.OrderCount = orderIds.Count;
        s.GrossRevenue = payments.Sum(p => p.Amount + p.DiscountAmount - p.TaxAmount);
        s.TotalDiscount = payments.Sum(p => p.DiscountAmount);
        s.TotalTax = payments.Sum(p => p.TaxAmount);
        s.NetRevenue = netRevenue;
        s.TotalRefunds = totalRefunds;
        s.NetRevenueAfterRefunds = netRevenue - totalRefunds;
        s.AverageOrderValue = orderIds.Count > 0 ? netRevenue / orderIds.Count : 0;
        s.DineInCount = orderIds.Count(id => dineInIds.Contains(id));
        s.TakeawayCount = s.OrderCount - s.DineInCount;

        // additive
        s.ReservationFeeTotal = payments.Sum(p => p.ReservationFee);
        s.GrossExFee = s.GrossRevenue - s.ReservationFeeTotal;
        s.ByPaymentMethod = ByMethod(payments);
    }

    // Groups already-fetched payments and refunds by business date for a daily breakdown.
    private List<SalesTrendPointDto> BuildDailyBreakdown(
        List<Payment> payments, List<Refund> refunds)
    {
        var rows = payments
            .GroupBy(p => _clock.ToBusinessDate(p.PaymentDate))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var bd = g.Key;
                var dayPayments = g.ToList();
                var dayRefunds = refunds
                    .Where(r => _clock.ToBusinessDate(r.RefundDate) == bd)
                    .Sum(r => r.Amount);
                var netRev = dayPayments.Sum(p => p.Amount);
                return new SalesTrendPointDto
                {
                    Date = bd,
                    NetRevenue = netRev,
                    TotalRefunds = dayRefunds,
                    NetRevenueAfterRefunds = netRev - dayRefunds,
                    OrderCount = dayPayments.Select(p => p.OrderID).Distinct().Count()
                };
            })
            .ToList();

        // Refund-only days: no sales, so no row above. Add them (zero sales, refund amount) so the
        // rows' refunds add up to the period total. Existing rows are untouched.
        var have = rows.Select(r => r.Date).ToHashSet();
        foreach (var g in refunds.GroupBy(r => _clock.ToBusinessDate(r.RefundDate)).Where(g => !have.Contains(g.Key)))
        {
            var amt = g.Sum(r => r.Amount);
            rows.Add(new SalesTrendPointDto
            {
                Date = g.Key, NetRevenue = 0, TotalRefunds = amt, NetRevenueAfterRefunds = -amt, OrderCount = 0
            });
        }
        return rows.OrderBy(r => r.Date).ToList();
    }

    // ---------------------------------------------------------------
    // SALES SUMMARY (single day)
    // ---------------------------------------------------------------

    public async Task<SalesSummaryDto> GetSalesSummaryAsync(DateOnly date)
    {
        var (start, endExclusive) = _clock.ToUtcRange(date, date);

        var payments = await _db.Payments
            .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                         p.PaymentStatus == PaymentStatus.Refunded)
                     && p.PaymentDate >= start && p.PaymentDate < endExclusive)
            .ToListAsync();

        var orderIds = payments.Select(p => p.OrderID).Distinct().ToList();

        var dineInCount = await _db.DineInOrders
            .CountAsync(o => orderIds.Contains(o.OrderID));
        var takeawayCount = await _db.TakeawayOrders
            .CountAsync(o => orderIds.Contains(o.OrderID));

        var totalRefunds = await _db.Refunds
            .Where(r => r.RefundDate >= start && r.RefundDate < endExclusive)
            .SumAsync(r => r.Amount);

        var netRevenue = payments.Sum(p => p.Amount);
        var grossRevenue = payments.Sum(p => p.Amount + p.DiscountAmount - p.TaxAmount);
        var feeTotal = payments.Sum(p => p.ReservationFee);

        return new SalesSummaryDto
        {
            ReservationFeeTotal = feeTotal,
            GrossExFee = grossRevenue - feeTotal,
            ByPaymentMethod = ByMethod(payments),
            Date = date,
            OrderCount = orderIds.Count,
            GrossRevenue = grossRevenue,
            TotalDiscount = payments.Sum(p => p.DiscountAmount),
            TotalTax = payments.Sum(p => p.TaxAmount),
            NetRevenue = netRevenue,
            TotalRefunds = totalRefunds,
            NetRevenueAfterRefunds = netRevenue - totalRefunds,
            AverageOrderValue = orderIds.Count > 0 ? netRevenue / orderIds.Count : 0,
            DineInCount = dineInCount,
            TakeawayCount = takeawayCount
        };
    }

    // ---------------------------------------------------------------
    // SALES TREND (grouped by business day across a range)
    // ---------------------------------------------------------------

    public async Task<List<SalesTrendPointDto>> GetSalesTrendAsync(DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var payments = await _db.Payments
            .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                         p.PaymentStatus == PaymentStatus.Refunded)
                     && p.PaymentDate >= start && p.PaymentDate < endExclusive)
            .ToListAsync();

        var refunds = await _db.Refunds
            .Where(r => r.RefundDate >= start && r.RefundDate < endExclusive)
            .ToListAsync();

        return BuildDailyBreakdown(payments, refunds);
    }

    // ---------------------------------------------------------------
    // WEEKLY SALES  (ISO week — one query for the whole week)
    // ---------------------------------------------------------------

    public async Task<WeeklySalesDto> GetWeeklySalesAsync(int year, int week)
    {
        var monday = ISOWeek.ToDateTime(year, week, DayOfWeek.Monday);
        return await BuildWeeklyAsync(DateOnly.FromDateTime(monday), year, week);
    }

    // Week that contains `date`, starting on `weekStartsOn` (default Monday).
    // Year/Week in the result are the ISO year/week of the START date (exact ISO only when weekStartsOn = Monday).
    public async Task<WeeklySalesDto> GetWeeklySalesByDateAsync(DateOnly date, DayOfWeek weekStartsOn)
    {
        var back = ((int)date.DayOfWeek - (int)weekStartsOn + 7) % 7;
        var start = date.AddDays(-back);
        var startDt = start.ToDateTime(TimeOnly.MinValue);
        return await BuildWeeklyAsync(start, ISOWeek.GetYear(startDt), ISOWeek.GetWeekOfYear(startDt));
    }

    private async Task<WeeklySalesDto> BuildWeeklyAsync(DateOnly startDate, int year, int week)
    {
        var endDate = startDate.AddDays(6);

        var (startUtc, endExclusiveUtc) = _clock.ToUtcRange(startDate, endDate);
        var (payments, refunds, dineInIds) = await LoadPeriodDataAsync(startUtc, endExclusiveUtc);

        var dto = new WeeklySalesDto
        {
            Year = year,
            Week = week,
            StartDate = startDate,
            EndDate = endDate
        };
        FillSummary(dto, payments, refunds, dineInIds);
        dto.DailyBreakdown = BuildPeriodDays(payments, refunds);
        return dto;
    }

    // ---------------------------------------------------------------
    // MONTHLY SALES  (one query for the whole month)
    // ---------------------------------------------------------------

    public async Task<MonthlySalesDto> GetMonthlySalesAsync(int year, int month)
    {
        var startDate = new DateOnly(year, month, 1);
        var endDate = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

        var (startUtc, endExclusiveUtc) = _clock.ToUtcRange(startDate, endDate);
        var (payments, refunds, dineInIds) = await LoadPeriodDataAsync(startUtc, endExclusiveUtc);

        var dto = new MonthlySalesDto { Year = year, Month = month };
        FillSummary(dto, payments, refunds, dineInIds);
        dto.DailyBreakdown = BuildPeriodDays(payments, refunds);
        return dto;
    }

    // ---------------------------------------------------------------
    // YEARLY SALES  (one query for the whole year, grouped by month)
    // ---------------------------------------------------------------

    public async Task<YearlySalesDto> GetYearlySalesAsync(int year)
    {
        var startDate = new DateOnly(year, 1, 1);
        var endDate = new DateOnly(year, 12, 31);

        var (startUtc, endExclusiveUtc) = _clock.ToUtcRange(startDate, endDate);
        var (payments, refunds, dineInIds) = await LoadPeriodDataAsync(startUtc, endExclusiveUtc);

        var dto = new YearlySalesDto { Year = year };
        FillSummary(dto, payments, refunds, dineInIds);

        // Group in memory by business month — EF cannot translate TimeZoneInfo.
        dto.MonthlyBreakdown = payments
            .GroupBy(p => _clock.ToBusinessDate(p.PaymentDate).Month)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var monthNum = g.Key;
                var monthPayments = g.ToList();
                var monthRefunds = refunds
                    .Where(r => _clock.ToBusinessDate(r.RefundDate).Month == monthNum)
                    .Sum(r => r.Amount);
                var netRev = monthPayments.Sum(p => p.Amount);
                var monthOrders = monthPayments.Select(p => p.OrderID).Distinct().Count();
                var monthGross = monthPayments.Sum(p => p.Amount + p.DiscountAmount - p.TaxAmount);
                var monthFee = monthPayments.Sum(p => p.ReservationFee);
                return new MonthlyBreakdownDto
                {
                    ReservationFeeTotal = monthFee,
                    GrossExFee = monthGross - monthFee,
                    AverageOrderValue = monthOrders > 0 ? netRev / monthOrders : 0,
                    Month = monthNum,
                    OrderCount = monthOrders,
                    GrossRevenue = monthGross,
                    TotalDiscount = monthPayments.Sum(p => p.DiscountAmount),
                    TotalTax = monthPayments.Sum(p => p.TaxAmount),
                    NetRevenue = netRev,
                    TotalRefunds = monthRefunds,
                    NetRevenueAfterRefunds = netRev - monthRefunds
                };
            })
            .ToList();

        // Refund-only months: added with zero sales so the rows' refunds add up to the year total.
        var haveMonths = dto.MonthlyBreakdown.Select(m => m.Month).ToHashSet();
        foreach (var g in refunds.GroupBy(r => _clock.ToBusinessDate(r.RefundDate).Month)
                                 .Where(g => !haveMonths.Contains(g.Key)))
        {
            var amt = g.Sum(r => r.Amount);
            dto.MonthlyBreakdown.Add(new MonthlyBreakdownDto
            {
                Month = g.Key, TotalRefunds = amt, NetRevenueAfterRefunds = -amt
            });
        }
        dto.MonthlyBreakdown = dto.MonthlyBreakdown.OrderBy(m => m.Month).ToList();

        return dto;
    }

    // ---------------------------------------------------------------
    // SALES BY PAYMENT METHOD
    // ---------------------------------------------------------------

    public async Task<List<SalesByPaymentMethodDto>> GetSalesByPaymentMethodAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var payments = await _db.Payments
            .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                         p.PaymentStatus == PaymentStatus.Refunded)
                     && p.PaymentDate >= start && p.PaymentDate < endExclusive)
            .ToListAsync();

        return payments
            .GroupBy(p => p.PaymentMethod)
            .Select(g => new SalesByPaymentMethodDto
            {
                PaymentMethod = g.Key.ToString(),
                Count = g.Count(),
                TotalAmount = g.Sum(p => p.Amount)
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToList();
    }

    // ---------------------------------------------------------------
    // SALES BY CATEGORY
    // ---------------------------------------------------------------

    public async Task<List<SalesByCategoryDto>> GetSalesByCategoryAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var paidOrderIds = await _db.Payments
            .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                         p.PaymentStatus == PaymentStatus.Refunded)
                     && p.PaymentDate >= start && p.PaymentDate < endExclusive)
            .Select(p => p.OrderID)
            .Distinct()
            .ToListAsync();

        // Load modifiers and item-level discounts for accurate line revenue.
        // Order-level discounts and tax are not allocated to individual category lines.
        var items = await _db.OrderItems
            .Include(oi => oi.MenuItem)
                .ThenInclude(mi => mi.Category)
            .Include(oi => oi.Modifiers)
            .Include(oi => oi.ItemDiscounts)
            .Where(oi => paidOrderIds.Contains(oi.OrderID) && !oi.IsVoided)
            .ToListAsync();

        return items
            .GroupBy(oi => oi.MenuItem.Category.Name)
            .Select(g => new SalesByCategoryDto
            {
                CategoryName = g.Key,
                // Line revenue: (UnitPrice + Σ modifier prices) × Qty − item-level discounts.
                // Order-level discounts and tax are not allocated to individual lines.
                Revenue = g.Sum(oi =>
                {
                    var lineGross = (oi.UnitPrice +
                        oi.Modifiers.Sum(m => m.PriceAtOrder * m.Quantity)) * oi.Quantity;
                    var lineDiscount = oi.ItemDiscounts.Sum(id => id.AmountApplied);
                    return Math.Max(0, lineGross - lineDiscount);
                }),
                QuantitySold = g.Sum(oi => oi.Quantity)
            })
            .OrderByDescending(x => x.Revenue)
            .ToList();
    }

    // ---------------------------------------------------------------
    // BEST / WORST SELLING ITEMS
    // ---------------------------------------------------------------

    public async Task<List<BestSellingItemDto>> GetBestSellingItemsAsync(
        DateOnly startDate, DateOnly endDate, int topN)
    {
        var items = await GetSoldItemsInRangeAsync(startDate, endDate);
        return items.OrderByDescending(x => x.QuantitySold).Take(topN).ToList();
    }

    public async Task<List<BestSellingItemDto>> GetWorstSellingItemsAsync(
        DateOnly startDate, DateOnly endDate, int bottomN)
    {
        var items = await GetSoldItemsInRangeAsync(startDate, endDate);
        return items.OrderBy(x => x.QuantitySold).Take(bottomN).ToList();
    }

    private async Task<List<BestSellingItemDto>> GetSoldItemsInRangeAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var paidOrderIds = await _db.Payments
            .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                         p.PaymentStatus == PaymentStatus.Refunded)
                     && p.PaymentDate >= start && p.PaymentDate < endExclusive)
            .Select(p => p.OrderID)
            .Distinct()
            .ToListAsync();

        // Load modifiers and item-level discounts for accurate line revenue.
        // Order-level discounts and tax are not allocated to individual lines.
        var items = await _db.OrderItems
            .Include(oi => oi.MenuItem)
            .Include(oi => oi.Modifiers)
            .Include(oi => oi.ItemDiscounts)
            .Where(oi => paidOrderIds.Contains(oi.OrderID) && !oi.IsVoided)
            .ToListAsync();

        return items
            .GroupBy(oi => new { oi.MenuItemID, oi.MenuItem.Name })
            .Select(g => new BestSellingItemDto
            {
                MenuItemID = g.Key.MenuItemID,
                MenuItemName = g.Key.Name,
                QuantitySold = g.Sum(oi => oi.Quantity),
                // Line revenue: (UnitPrice + Σ modifier prices) × Qty − item-level discounts.
                // Order-level discounts and tax are not allocated to individual lines.
                Revenue = g.Sum(oi =>
                {
                    var lineGross = (oi.UnitPrice +
                        oi.Modifiers.Sum(m => m.PriceAtOrder * m.Quantity)) * oi.Quantity;
                    var lineDiscount = oi.ItemDiscounts.Sum(id => id.AmountApplied);
                    return Math.Max(0, lineGross - lineDiscount);
                })
            })
            .ToList();
    }

    // ---------------------------------------------------------------
    // STAFF SALES PERFORMANCE
    // ---------------------------------------------------------------

    public async Task<List<StaffSalesPerformanceDto>> GetStaffSalesPerformanceAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var orders = await _db.Orders
            .Include(o => o.CreatedByStaff)
            .Include(o => o.Payments)
            .Where(o => o.Payments.Any(p =>
                (p.PaymentStatus == PaymentStatus.Completed ||
                 p.PaymentStatus == PaymentStatus.Refunded)
                && p.PaymentDate >= start && p.PaymentDate < endExclusive))
            .ToListAsync();

        return orders
            .GroupBy(o => new { o.CreatedByStaffID, o.CreatedByStaff.Name })
            .Select(g => new StaffSalesPerformanceDto
            {
                StaffID = g.Key.CreatedByStaffID,
                StaffName = g.Key.Name,
                OrderCount = g.Count(),
                // Only payments made INSIDE the range (an order paid partly outside is credited only
                // the part paid in the range), so the total equals sales/summary netRevenue.
                TotalRevenue = g.Sum(o => o.Payments
                    .Where(p => (p.PaymentStatus == PaymentStatus.Completed ||
                                 p.PaymentStatus == PaymentStatus.Refunded)
                             && p.PaymentDate >= start && p.PaymentDate < endExclusive)
                    .Sum(p => p.Amount))
            })
            .OrderByDescending(x => x.TotalRevenue)
            .ToList();
    }

    // ---------------------------------------------------------------
    // TRANSACTIONS — one row per closed order / invoice
    // ---------------------------------------------------------------

    public async Task<List<TransactionRowDto>> GetTransactionsAsync(
        DateOnly startDate, DateOnly endDate, int? menuItemId)
    {
        var (startUtc, endExclusiveUtc) = _clock.ToUtcRange(startDate, endDate);

        // Filter by business date of PaidAt (UTC).
        var orders = await _db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Payments)
                .ThenInclude(p => p.ProcessedByStaff)
            .Where(o => o.PaidAt != null
                     && o.PaidAt >= startUtc
                     && o.PaidAt < endExclusiveUtc)
            .ToListAsync();

        var orderIds = orders.Select(o => o.OrderID).ToList();

        // Table numbers for dine-in orders.
        var dineInTables = await _db.DineInOrders
            .Include(d => d.Table)
            .Where(d => orderIds.Contains(d.OrderID))
            .Select(d => new { d.OrderID, d.Table.TableNumber })
            .ToListAsync();
        var tableByOrderId = dineInTables.ToDictionary(d => d.OrderID, d => d.TableNumber);

        // Refund totals per payment.
        var paymentIds = orders.SelectMany(o => o.Payments).Select(p => p.PaymentID).ToList();
        var refundTotalByPaymentId = (await _db.Refunds
            .Where(r => paymentIds.Contains(r.PaymentID))
            .ToListAsync())
            .GroupBy(r => r.PaymentID)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));

        // Optional: keep only orders that contain a specific menu item.
        if (menuItemId.HasValue)
        {
            var matchingOrderIds = (await _db.OrderItems
                .Where(oi => !oi.IsVoided
                          && oi.MenuItemID == menuItemId.Value
                          && orderIds.Contains(oi.OrderID))
                .Select(oi => oi.OrderID)
                .Distinct()
                .ToListAsync())
                .ToHashSet();

            orders = orders.Where(o => matchingOrderIds.Contains(o.OrderID)).ToList();
        }

        return orders
            .OrderBy(o => o.PaidAt)
            .Select(o =>
            {
                var payments = o.Payments.OrderBy(p => p.PaymentDate).ToList();
                var finalPayment = payments.LastOrDefault();

                // Use Order snapshot columns when available (set at pay-time).
                // For legacy orders (Subtotal is null), fall back to payment-recorded values.
                decimal subtotal, discountAmount, taxAmount, reservationFee, netAmount;

                if (o.Subtotal.HasValue)
                {
                    subtotal = o.Subtotal.Value;
                    discountAmount = (o.ItemDiscountTotal ?? 0) + (o.OrderDiscountTotal ?? 0);
                    taxAmount = o.TaxAmount ?? 0;
                    reservationFee = o.ReservationFee ?? 0;
                    netAmount = subtotal - discountAmount + taxAmount + reservationFee;
                }
                else
                {
                    // Legacy: final payment holds full order totals; sum of Amounts is the grand total.
                    netAmount = payments.Sum(p => p.Amount);
                    discountAmount = finalPayment?.DiscountAmount ?? 0;
                    taxAmount = finalPayment?.TaxAmount ?? 0;
                    reservationFee = finalPayment?.ReservationFee ?? 0;
                    subtotal = netAmount + discountAmount - taxAmount - reservationFee;
                }

                var distinctMethods = payments.Select(p => p.PaymentMethod).Distinct().ToList();
                var methodStr = distinctMethods.Count == 1
                    ? distinctMethods[0].ToString()
                    : "Split";

                var totalRefunded = payments.Sum(p =>
                    refundTotalByPaymentId.TryGetValue(p.PaymentID, out var ra) ? ra : 0);

                tableByOrderId.TryGetValue(o.OrderID, out var tableNumber);

                return new TransactionRowDto
                {
                    OrderID = o.OrderID,
                    DailyOrderNumber = o.DailyOrderNumber,
                    OrderBusinessDate = o.OrderBusinessDate,
                    InvoiceNumber = o.InvoiceNumber,
                    OrderType = tableByOrderId.ContainsKey(o.OrderID) ? "DineIn" : "Takeaway",
                    TableNumber = tableNumber,
                    CustomerName = o.Customer?.Name,
                    ProcessedByStaffName = finalPayment?.ProcessedByStaff?.Name,
                    PaymentDate = finalPayment?.PaymentDate,
                    Subtotal = subtotal,
                    DiscountAmount = discountAmount,
                    TaxAmount = taxAmount,
                    ReservationFee = reservationFee,
                    NetAmount = netAmount,
                    PaymentMethod = methodStr,
                    Payments = payments.Select(p => new TransactionPaymentDto
                    {
                        PaymentID = p.PaymentID,
                        PaymentMethod = p.PaymentMethod.ToString(),
                        Amount = p.Amount,
                        PaymentDate = p.PaymentDate
                    }).ToList(),
                    TotalRefunded = totalRefunded
                };
            })
            .ToList();
    }

    // ---------------------------------------------------------------
    // DISCOUNTS GIVEN
    // ---------------------------------------------------------------

    // The discount rows stored when the bill was made, for orders fully paid in the period (by the
    // time of the final payment, as in Sales Summary). Nothing is recalculated: each order adds up
    // to the discount on its receipt. 4 queries, whatever the length of the period.
    public async Task<List<DiscountsGivenReportDto>> GetDiscountsGivenReportAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        // Refunded orders stay in: the discount was given.
        var paid = _db.Orders.AsNoTracking()
            .Where(o => o.PaidAt != null && o.CancelledAt == null
                     && o.Payments.Any(p => p.PaymentDate >= start && p.PaymentDate < endExclusive)
                     && !o.Payments.Any(p => p.PaymentDate >= endExclusive));

        var orders = await paid
            .Select(o => new
            {
                o.OrderID,
                o.Subtotal,
                o.ItemDiscountTotal,
                o.OrderDiscountTotal,
                PaymentDiscount = o.Payments.Sum(p => p.DiscountAmount)
            })
            .ToListAsync();

        var paidIds = paid.Select(o => o.OrderID);

        var orderRows = (await _db.OrderDiscounts.AsNoTracking()
                .Where(d => paidIds.Contains(d.OrderID))
                .Select(d => new { d.OrderID, d.DiscountID, d.AmountApplied })
                .ToListAsync())
            .Select(d => new DiscountUse(d.OrderID, d.DiscountID, false, d.AmountApplied));

        var itemRows = (await _db.OrderItemDiscounts.AsNoTracking()
                .Where(d => !d.OrderItem.IsVoided && paidIds.Contains(d.OrderItem.OrderID))
                .Select(d => new { d.OrderItem.OrderID, d.DiscountID, d.AmountApplied })
                .ToListAsync())
            .Select(d => new DiscountUse(d.OrderID, d.DiscountID, true, d.AmountApplied));

        var rowsByOrder = orderRows.Concat(itemRows).ToLookup(r => r.OrderID);

        var uses = new List<DiscountUse>();
        foreach (var o in orders)
        {
            var rows = rowsByOrder[o.OrderID].ToList();
            if (o.Subtotal.HasValue)
            {
                // The stored order totals are what the receipt shows.
                uses.AddRange(MatchCharged(o.OrderID, true,
                    rows.Where(r => r.IsItem).ToList(), o.ItemDiscountTotal ?? 0m));
                uses.AddRange(MatchCharged(o.OrderID, false,
                    rows.Where(r => !r.IsItem).ToList(), o.OrderDiscountTotal ?? 0m));
            }
            else
            {
                // Paid before totals were stored on the order: the receipt shows the payment figure.
                uses.AddRange(MatchCharged(o.OrderID, false, rows, o.PaymentDiscount));
            }
        }

        var ids = uses.Select(u => u.DiscountID).Distinct().ToList();
        var discounts = await _db.Discounts.AsNoTracking()
            .Where(d => ids.Contains(d.DiscountID))
            .ToDictionaryAsync(d => d.DiscountID);

        return uses
            .Where(u => u.Amount > 0)
            .GroupBy(u => u.DiscountID)
            .Select(g =>
            {
                // Current name and category: renaming a discount relabels its history.
                discounts.TryGetValue(g.Key, out var discount);
                return new DiscountsGivenReportDto
                {
                    DiscountID = g.Key,
                    DiscountName = discount?.Name
                        ?? (g.Key == 0 ? "Not recorded" : $"Deleted discount #{g.Key}"),
                    DiscountCategory = discount?.DiscountCategory.ToString() ?? "Unknown",
                    TimesUsed = g.Count(),
                    OrderUses = g.Count(u => !u.IsItem),
                    ItemUses = g.Count(u => u.IsItem),
                    TotalAmountGiven = g.Sum(u => u.Amount)
                };
            })
            .OrderByDescending(x => x.TotalAmountGiven)
            .ThenBy(x => x.DiscountName)
            .ToList();
    }

    private sealed record DiscountUse(int OrderID, int DiscountID, bool IsItem, decimal Amount);

    // Rows can differ from the charged total by rounding (or by capping at the line or bill). The
    // charged total wins: the difference goes on the largest rows, in this report only.
    private static List<DiscountUse> MatchCharged(
        int orderId, bool isItem, List<DiscountUse> rows, decimal charged)
    {
        var result = rows.OrderByDescending(r => r.Amount).ToList();
        var difference = charged - result.Sum(r => r.Amount);

        if (difference > 0)
        {
            if (result.Count == 0)
                result.Add(new DiscountUse(orderId, 0, isItem, difference));
            else
                result[0] = result[0] with { Amount = result[0].Amount + difference };
        }

        for (var i = 0; difference < 0 && i < result.Count; i++)
        {
            var take = Math.Min(result[i].Amount, -difference);
            result[i] = result[i] with { Amount = result[i].Amount - take };
            difference += take;
        }

        return result;
    }

    // ---------------------------------------------------------------
    // REFUNDS
    // ---------------------------------------------------------------

    public async Task<List<RefundReportItemDto>> GetRefundReportAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var refunds = await _db.Refunds
            .Include(r => r.ApprovedByStaff)
            .Include(r => r.Payment)
            .Where(r => r.RefundDate >= start && r.RefundDate < endExclusive)
            .OrderByDescending(r => r.RefundDate)
            .ToListAsync();

        return refunds.Select(r => new RefundReportItemDto
        {
            RefundID = r.RefundID,
            PaymentID = r.PaymentID,
            OrderID = r.Payment.OrderID,
            Amount = r.Amount,
            Reason = r.Reason,
            ApprovedByStaffName = r.ApprovedByStaff.Name,
            RefundDate = r.RefundDate
        }).ToList();
    }

    // ---------------------------------------------------------------
    // VOIDS
    // ---------------------------------------------------------------

    public async Task<List<VoidReportItemDto>> GetVoidReportAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var voided = await _db.OrderItems
            .Include(oi => oi.MenuItem)
            .Include(oi => oi.VoidedByStaff)
            .Where(oi => oi.IsVoided
                      && oi.VoidedAt >= start && oi.VoidedAt < endExclusive)
            .OrderByDescending(oi => oi.VoidedAt)
            .ToListAsync();

        return voided.Select(oi => new VoidReportItemDto
        {
            OrderItemID = oi.OrderItemID,
            OrderID = oi.OrderID,
            MenuItemName = oi.MenuItem.Name,
            LostValue = oi.UnitPrice * oi.Quantity,
            VoidReason = oi.VoidReason,
            VoidedByStaffName = oi.VoidedByStaff?.Name ?? "Unknown",
            VoidedAt = oi.VoidedAt!.Value
        }).ToList();
    }

    // ---------------------------------------------------------------
    // KITCHEN TIMING
    // ---------------------------------------------------------------

    public async Task<List<KitchenTimingReportDto>> GetKitchenTimingReportAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var (start, endExclusive) = _clock.ToUtcRange(startDate, endDate);

        var tickets = await _db.KitchenTickets
            .Where(kt => kt.SentAt >= start && kt.SentAt < endExclusive
                      && kt.AcceptedAt != null && kt.ReadyAt != null)
            .ToListAsync();

        return tickets
            .GroupBy(kt => kt.Station)
            .Select(g => new KitchenTimingReportDto
            {
                Station = g.Key.ToString(),
                TicketCount = g.Count(),
                AvgAcceptMinutes = g.Average(kt =>
                    (kt.AcceptedAt!.Value - kt.SentAt).TotalMinutes),
                AvgPrepMinutes = g.Average(kt =>
                    (kt.ReadyAt!.Value - kt.AcceptedAt!.Value).TotalMinutes),
                AvgTotalMinutes = g.Average(kt =>
                    (kt.ReadyAt!.Value - kt.SentAt).TotalMinutes)
            })
            .ToList();
    }

    // ---------------------------------------------------------------
    // RESERVATIONS
    // ---------------------------------------------------------------

    public async Task<ReservationStatsDto> GetReservationStatsAsync(
        DateOnly startDate, DateOnly endDate)
    {
        var reservations = await _db.Reservations
            .Where(r => r.ReservationDate >= startDate && r.ReservationDate <= endDate)
            .ToListAsync();

        var total = reservations.Count;
        var noShow = reservations.Count(r => r.Status == ReservationStatus.NoShow);

        return new ReservationStatsDto
        {
            TotalReservations = total,
            Confirmed = reservations.Count(r => r.Status == ReservationStatus.Confirmed),
            CheckedIn = reservations.Count(r => r.Status == ReservationStatus.CheckedIn),
            NoShow = noShow,
            Cancelled = reservations.Count(r => r.Status == ReservationStatus.Cancelled),
            NoShowRate = total > 0 ? Math.Round((double)noShow / total * 100, 1) : 0
        };
    }

    // ---------------------------------------------------------------
    // DASHBOARD
    // ---------------------------------------------------------------

    public async Task<DashboardDto> GetDashboardAsync()
    {
        var today = _clock.CurrentBusinessDate();

        var todaySales = await GetSalesSummaryAsync(today);

        var lowStockCount = await _db.InventoryItems.CountAsync(StockRules.Low);

        var todaysReservations = await _db.Reservations
            .CountAsync(r => r.ReservationDate == today
                && r.Status != ReservationStatus.Cancelled
                && r.Status != ReservationStatus.NoShow);

        // Active = still in the KDS workflow. Printed (PrintOnly mode) tickets are never active.
        var activeTickets = await _db.KitchenTickets
            .CountAsync(kt => kt.Status == KotStatus.New || kt.Status == KotStatus.Accepted);

        var occupiedTables = await _db.RestaurantTables
            .CountAsync(t => t.Status == TableStatus.Occupied);

        var totalTables = await _db.RestaurantTables.CountAsync();

        return new DashboardDto
        {
            TodaySales = todaySales,
            LowStockItemCount = lowStockCount,
            TodaysReservationCount = todaysReservations,
            ActiveKitchenTickets = activeTickets,
            OccupiedTables = occupiedTables,
            TotalTables = totalTables
        };
    }
}
