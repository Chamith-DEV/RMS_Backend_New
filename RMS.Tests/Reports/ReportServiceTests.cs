using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Reports;

// Report figures on SQLite with the real BusinessClock (Colombo, UTC+5:30). Times are written as Colombo wall-clock
// time with TestClock.ColomboLocalToUtc, so "00:00 Colombo" is 18:30 UTC the day before.
public class ReportServiceTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static DateTime Colombo(int y, int m, int d, int hh = 0, int mm = 0) =>
        TestClock.ColomboLocalToUtc(y, m, d, hh, mm);

    private ReportService Service(RMS.Infrastructure.Data.RMSDbContext db, int businessDayStartHour = 0) =>
        new(db, TestClock.Colombo(businessDayStartHour));

    // One paid takeaway order with a single payment. Returns the payment id.
    private int PaidOrder(decimal amount, DateTime paidUtc, int staff = 3, string invoice = "")
    {
        using var db = _sqlite.Create();
        var order = Seed.Order().ByStaff(staff).Invoice(invoice).Item(amount)
            .Snapshot(amount, 0m, 0m, 0m).Total(amount).PaidAt(paidUtc)
            .Payment(amount, paidUtc)
            .Build(db);
        return order.Payments.Single().PaymentID;
    }

    // ---- days with only refunds -------------------------------------------------------------

    [Fact]
    public async Task GetSalesTrendAsync_DayWithOnlyARefund_HasARowWithZeroOrdersAndNegativeNet()
    {
        var paymentId = PaidOrder(100m, Colombo(2026, 11, 10, 12));
        using (var db = _sqlite.Create()) Seed.Refund(db, paymentId, 30m, Colombo(2026, 11, 12, 15));

        using var read = _sqlite.Create();
        var trend = await Service(read).GetSalesTrendAsync(new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 12));

        var refundDay = Assert.Single(trend, r => r.Date == new DateOnly(2026, 11, 12));
        Assert.Equal(0, refundDay.OrderCount);
        Assert.Equal(0m, refundDay.NetRevenue);
        Assert.Equal(30m, refundDay.TotalRefunds);
        Assert.Equal(-30m, refundDay.NetRevenueAfterRefunds);
        Assert.Equal(new[] { new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 12) }, trend.Select(r => r.Date));
    }

    [Fact]
    public async Task GetWeeklySalesByDateAsync_DayWithOnlyARefund_AddsARowAndRowRefundsAddUpToTheTotal()
    {
        var paymentId = PaidOrder(100m, Colombo(2026, 11, 16, 12));          // Monday
        using (var db = _sqlite.Create())
        {
            Seed.Refund(db, paymentId, 20m, Colombo(2026, 11, 16, 18));      // same day
            Seed.Refund(db, paymentId, 10m, Colombo(2026, 11, 18, 9));       // Wednesday: refund only
        }

        using var read = _sqlite.Create();
        var week = await Service(read).GetWeeklySalesByDateAsync(new DateOnly(2026, 11, 17), DayOfWeek.Monday);

        var wednesday = Assert.Single(week.DailyBreakdown, r => r.Date == new DateOnly(2026, 11, 18));
        Assert.Equal(0, wednesday.OrderCount);
        Assert.Equal(-10m, wednesday.NetRevenueAfterRefunds);
        Assert.Equal(30m, week.TotalRefunds);
        Assert.Equal(week.TotalRefunds, week.DailyBreakdown.Sum(r => r.TotalRefunds));
        Assert.Equal(70m, week.NetRevenueAfterRefunds);
    }

    // ---- staff performance -------------------------------------------------------------------

    [Fact]
    public async Task GetStaffSalesPerformanceAsync_OrderPaidPartlyOutsideTheRange_CountsOnlyThePaymentsInsideIt()
    {
        using (var db = _sqlite.Create())
            Seed.Order().ByStaff(3).Item(100m).Snapshot(100m, 0m, 0m, 0m).Total(100m)
                .PaidAt(Colombo(2026, 11, 11, 13))
                .Payment(60m, Colombo(2026, 11, 10, 13))      // day before the range
                .Payment(40m, Colombo(2026, 11, 11, 13))      // inside the range
                .Build(db);

        using var read = _sqlite.Create();
        var service = Service(read);
        var day = new DateOnly(2026, 11, 11);
        var staff = await service.GetStaffSalesPerformanceAsync(day, day);

        var waiter = Assert.Single(staff);
        Assert.Equal(3, waiter.StaffID);
        Assert.Equal(1, waiter.OrderCount);
        Assert.Equal(40m, waiter.TotalRevenue);
        // ... and the staff total equals the sales summary of the same day.
        Assert.Equal((await service.GetSalesSummaryAsync(day)).NetRevenue, staff.Sum(s => s.TotalRevenue));
    }

    // ---- period boundaries use the Colombo business date --------------------------------------

    [Fact]
    public async Task GetWeeklySalesByDateAsync_PaymentsAroundMidnightColombo_FallInTheCorrectWeek()
    {
        PaidOrder(1m, Colombo(2026, 11, 15, 23, 59));   // Sunday night: previous week
        PaidOrder(10m, Colombo(2026, 11, 16, 0, 0));    // Monday 00:00 Colombo = Sunday 18:30 UTC: first moment of the week
        PaidOrder(100m, Colombo(2026, 11, 22, 23, 59)); // Sunday night: last moment of the week
        PaidOrder(1000m, Colombo(2026, 11, 23, 0, 0));  // next Monday: next week

        using var read = _sqlite.Create();
        var week = await Service(read).GetWeeklySalesByDateAsync(new DateOnly(2026, 11, 18), DayOfWeek.Monday);

        Assert.Equal(new DateOnly(2026, 11, 16), week.StartDate);
        Assert.Equal(new DateOnly(2026, 11, 22), week.EndDate);
        Assert.Equal(2, week.OrderCount);
        Assert.Equal(110m, week.NetRevenue);
    }

    [Fact]
    public async Task GetMonthlySalesAsync_PaymentsAroundMidnightColombo_FallInTheCorrectMonth()
    {
        PaidOrder(1m, Colombo(2026, 10, 31, 23, 59));
        PaidOrder(10m, Colombo(2026, 11, 1, 0, 0));      // its UTC date is still 31 October
        PaidOrder(100m, Colombo(2026, 11, 30, 23, 59));
        PaidOrder(1000m, Colombo(2026, 12, 1, 0, 0));

        using var read = _sqlite.Create();
        var month = await Service(read).GetMonthlySalesAsync(2026, 11);

        Assert.Equal(2, month.OrderCount);
        Assert.Equal(110m, month.NetRevenue);
        Assert.Equal(new[] { new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30) }, month.DailyBreakdown.Select(d => d.Date));
    }

    [Fact]
    public async Task GetYearlySalesAsync_PaymentsAroundNewYearColombo_FallInTheCorrectYearAndMonth()
    {
        PaidOrder(1m, Colombo(2025, 12, 31, 23, 59));
        PaidOrder(10m, Colombo(2026, 1, 1, 0, 0));       // its UTC date is 31 December 2025
        PaidOrder(100m, Colombo(2026, 12, 31, 23, 59));
        PaidOrder(1000m, Colombo(2027, 1, 1, 0, 0));

        using var read = _sqlite.Create();
        var year = await Service(read).GetYearlySalesAsync(2026);

        Assert.Equal(110m, year.NetRevenue);
        Assert.Equal(new[] { 1, 12 }, year.MonthlyBreakdown.Select(m => m.Month));
        Assert.Equal(10m, year.MonthlyBreakdown.Single(m => m.Month == 1).NetRevenue);
    }

    [Fact]
    public async Task GetSalesSummaryAsync_BusinessDayStartsAtSixAm_EarlyMorningSalesBelongToThePreviousDay()
    {
        PaidOrder(50m, Colombo(2026, 11, 18, 3, 0));     // 03:00 on the 18th = still business day the 17th
        PaidOrder(70m, Colombo(2026, 11, 18, 7, 0));

        using var read = _sqlite.Create();
        var service = Service(read, businessDayStartHour: 6);

        Assert.Equal(50m, (await service.GetSalesSummaryAsync(new DateOnly(2026, 11, 17))).NetRevenue);
        Assert.Equal(70m, (await service.GetSalesSummaryAsync(new DateOnly(2026, 11, 18))).NetRevenue);
    }

    // ---- paged transactions -------------------------------------------------------------------

    [Fact]
    public async Task GetTransactionsPagedAsync_Totals_EqualTheSumOfAllFilteredRowsAcrossPages()
    {
        // Five paid orders on 11 Nov with different tax and discounts, plus one outside the range.
        using (var db = _sqlite.Create())
        {
            for (var i = 1; i <= 5; i++)
            {
                var sub = 100m * i;
                var discount = 5m * i;
                var tax = Math.Round((sub - discount) * 0.1m, 2);
                var total = sub - discount + tax;
                Seed.Order().Item(sub).Snapshot(sub, discount, 0m, tax).Total(total)
                    .PaidAt(Colombo(2026, 11, 11, 10 + i))
                    .Payment(total, Colombo(2026, 11, 11, 10 + i), tax: tax, discount: discount)
                    .Build(db);
            }
            Seed.Order().Item(999m).Snapshot(999m, 0m, 0m, 0m).Total(999m)
                .PaidAt(Colombo(2026, 11, 20, 10)).Payment(999m, Colombo(2026, 11, 20, 10)).Build(db);
        }

        using var read = _sqlite.Create();
        var service = Service(read);
        var query = new TransactionQueryDto { StartDate = new DateOnly(2026, 11, 11), EndDate = new DateOnly(2026, 11, 11), PageSize = 2 };

        var rows = new List<TransactionRowDto>();
        TransactionsPageDto first = null!;
        for (var page = 1; page <= 3; page++)
        {
            query.Page = page;
            var result = await service.GetTransactionsPagedAsync(query);
            if (page == 1) first = result;
            rows.AddRange(result.Items);
        }

        Assert.Equal(5, first.TotalCount);
        Assert.Equal(3, first.TotalPages);
        Assert.Equal(5, rows.Count);
        Assert.Equal(rows.Count, rows.Select(r => r.OrderID).Distinct().Count());   // no row on two pages
        Assert.Equal(first.Totals.OrderCount, rows.Count);
        Assert.Equal(rows.Sum(r => r.Subtotal), first.Totals.Subtotal);
        Assert.Equal(rows.Sum(r => r.DiscountAmount), first.Totals.DiscountAmount);
        Assert.Equal(rows.Sum(r => r.TaxAmount), first.Totals.TaxAmount);
        Assert.Equal(rows.Sum(r => r.NetAmount), first.Totals.NetAmount);
        Assert.Equal(1500m, first.Totals.Subtotal);
    }

    [Fact]
    public async Task GetTransactionsPagedAsync_PaymentMethodFilter_TotalsCoverOnlyMatchingOrders()
    {
        using (var db = _sqlite.Create())
        {
            Seed.Order().Item(100m).Snapshot(100m, 0m, 0m, 0m).Total(100m).PaidAt(Colombo(2026, 11, 11, 10))
                .Payment(100m, Colombo(2026, 11, 11, 10), PaymentMethod.Cash).Build(db);
            Seed.Order().Item(200m).Snapshot(200m, 0m, 0m, 0m).Total(200m).PaidAt(Colombo(2026, 11, 11, 11))
                .Payment(200m, Colombo(2026, 11, 11, 11), PaymentMethod.Card).Build(db);
        }

        using var read = _sqlite.Create();
        var result = await Service(read).GetTransactionsPagedAsync(new TransactionQueryDto
        {
            StartDate = new DateOnly(2026, 11, 11), EndDate = new DateOnly(2026, 11, 11), PaymentMethod = "Card"
        });

        Assert.Equal(1, result.TotalCount);
        Assert.Equal(200m, result.Totals.NetAmount);
        Assert.Equal("Card", Assert.Single(result.Items).PaymentMethod);
    }

    [Fact]
    public async Task GetTransactionsPagedAsync_InvoiceExactVersusContains_MatchWholeNumberOrPart()
    {
        PaidOrder(10m, Colombo(2026, 11, 11, 10), invoice: "INV-2026-000012");
        PaidOrder(20m, Colombo(2026, 11, 11, 11), invoice: "INV-2026-000123");
        PaidOrder(30m, Colombo(2026, 11, 11, 12), invoice: "INV-2026-000999");

        using var read = _sqlite.Create();
        var service = Service(read);
        TransactionQueryDto Query(string text, bool exact) => new()
        {
            StartDate = new DateOnly(2026, 11, 11), EndDate = new DateOnly(2026, 11, 11),
            InvoiceNumber = text, InvoiceExact = exact
        };

        var exact = await service.GetTransactionsPagedAsync(Query("INV-2026-000012", exact: true));
        Assert.Equal("INV-2026-000012", Assert.Single(exact.Items).InvoiceNumber);

        // "00012" is part of both ...000012 and ...000123, but is not a whole invoice number.
        var partialAsExact = await service.GetTransactionsPagedAsync(Query("00012", exact: true));
        Assert.Empty(partialAsExact.Items);

        var contains = await service.GetTransactionsPagedAsync(Query("00012", exact: false));
        Assert.Equal(new[] { "INV-2026-000123", "INV-2026-000012" }, contains.Items.Select(i => i.InvoiceNumber));   // newest first
    }
}
