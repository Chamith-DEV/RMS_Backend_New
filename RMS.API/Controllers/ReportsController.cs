using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class ReportsController : ControllerBase
{
    private readonly IReportService _reportService;
    private readonly IBusinessClock _clock;

    public ReportsController(IReportService reportService, IBusinessClock clock)
    {
        _reportService = reportService;
        _clock = clock;
    }

    // ---------------------------------------------------------------
    // VALIDATION HELPERS
    // ---------------------------------------------------------------

    private IActionResult? ValidateDateRange(DateOnly startDate, DateOnly endDate)
    {
        if (startDate > endDate)
            return BadRequest(new ErrorDto
            {
                Message = "startDate must not be after endDate.",
                Code = "INVALID_DATE_RANGE"
            });
        return null;
    }

    private IActionResult? ValidateN(int n, string paramName)
    {
        if (n < 1 || n > 100)
            return BadRequest(new ErrorDto
            {
                Message = $"{paramName} must be between 1 and 100.",
                Code = "INVALID_PARAMETER"
            });
        return null;
    }

    // ---------------------------------------------------------------
    // DASHBOARD
    // ---------------------------------------------------------------

    // GET /api/reports/dashboard
    [HttpGet("dashboard")]
    [ProducesResponseType<DashboardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboard() =>
        Ok(await _reportService.GetDashboardAsync());

    // ---------------------------------------------------------------
    // SALES — DAILY / TREND
    // ---------------------------------------------------------------

    // GET /api/reports/sales/summary?date=2026-08-05
    [HttpGet("sales/summary")]
    [ProducesResponseType<SalesSummaryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSalesSummary([FromQuery] DateOnly? date)
    {
        var target = date ?? _clock.CurrentBusinessDate();
        return Ok(await _reportService.GetSalesSummaryAsync(target));
    }

    // GET /api/reports/sales/trend?startDate=2026-08-01&endDate=2026-08-05
    [HttpGet("sales/trend")]
    [ProducesResponseType<List<SalesTrendPointDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSalesTrend(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetSalesTrendAsync(startDate, endDate));
    }

    // ---------------------------------------------------------------
    // SALES — WEEKLY / MONTHLY / YEARLY
    // ---------------------------------------------------------------

    // GET /api/reports/sales/weekly?year=2026&week=35
    [HttpGet("sales/weekly")]
    [ProducesResponseType<WeeklySalesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    // ... or by date: ?date=2026-11-18&weekStartsOn=Monday (default Monday): the week containing `date`.
    public async Task<IActionResult> GetWeeklySales(
        [FromQuery] int year, [FromQuery] int week,
        [FromQuery] DateOnly? date, [FromQuery] DayOfWeek weekStartsOn = DayOfWeek.Monday)
    {
        if (date.HasValue)
        {
            if (!Enum.IsDefined(weekStartsOn))
                return BadRequest(new ErrorDto { Message = "weekStartsOn must be a day name, e.g. Monday.", Code = "INVALID_PARAMETER" });
            return Ok(await _reportService.GetWeeklySalesByDateAsync(date.Value, weekStartsOn));
        }
        if (year == 0 && week == 0)
            return BadRequest(new ErrorDto
            {
                Message = "Provide either year and week, or date.",
                Code = "INVALID_PARAMETER"
            });

        var maxWeek = ISOWeek.GetWeeksInYear(year);
        if (week < 1 || week > maxWeek)
            return BadRequest(new ErrorDto
            {
                Message = $"week must be between 1 and {maxWeek} for year {year}.",
                Code = "INVALID_PARAMETER"
            });
        return Ok(await _reportService.GetWeeklySalesAsync(year, week));
    }

    // GET /api/reports/sales/monthly?year=2026&month=8
    [HttpGet("sales/monthly")]
    [ProducesResponseType<MonthlySalesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetMonthlySales([FromQuery] int year, [FromQuery] int month)
    {
        var err = ValidateN(month, "month");
        if (err != null) return err;
        if (month > 12)
            return BadRequest(new ErrorDto
            {
                Message = "month must be between 1 and 12.",
                Code = "INVALID_PARAMETER"
            });
        return Ok(await _reportService.GetMonthlySalesAsync(year, month));
    }

    // GET /api/reports/sales/yearly?year=2026
    [HttpGet("sales/yearly")]
    [ProducesResponseType<YearlySalesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetYearlySales([FromQuery] int year) =>
        Ok(await _reportService.GetYearlySalesAsync(year));

    // ---------------------------------------------------------------
    // TRANSACTIONS
    // ---------------------------------------------------------------

    // GET /api/reports/sales/transactions?startDate=...&endDate=...&menuItemId=
    [HttpGet("sales/transactions")]
    [ProducesResponseType<List<TransactionRowDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] DateOnly startDate,
        [FromQuery] DateOnly endDate,
        [FromQuery] int? menuItemId)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetTransactionsAsync(startDate, endDate, menuItemId));
    }

    // ---------------------------------------------------------------
    // SALES — BY DIMENSION
    // ---------------------------------------------------------------

    // GET /api/reports/sales/by-payment-method?startDate=...&endDate=...
    [HttpGet("sales/by-payment-method")]
    [ProducesResponseType<List<SalesByPaymentMethodDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSalesByPaymentMethod(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetSalesByPaymentMethodAsync(startDate, endDate));
    }

    // GET /api/reports/sales/by-category?startDate=...&endDate=...
    [HttpGet("sales/by-category")]
    [ProducesResponseType<List<SalesByCategoryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSalesByCategory(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetSalesByCategoryAsync(startDate, endDate));
    }

    // ---------------------------------------------------------------
    // ITEMS
    // ---------------------------------------------------------------

    // GET /api/reports/items/best-selling?startDate=...&endDate=...&topN=10
    [HttpGet("items/best-selling")]
    [ProducesResponseType<List<BestSellingItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetBestSelling(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate, [FromQuery] int topN = 10)
    {
        var err = ValidateDateRange(startDate, endDate) ?? ValidateN(topN, "topN");
        if (err != null) return err;
        return Ok(await _reportService.GetBestSellingItemsAsync(startDate, endDate, topN));
    }

    // GET /api/reports/items/worst-selling?startDate=...&endDate=...&bottomN=10
    [HttpGet("items/worst-selling")]
    [ProducesResponseType<List<BestSellingItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetWorstSelling(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate, [FromQuery] int bottomN = 10)
    {
        var err = ValidateDateRange(startDate, endDate) ?? ValidateN(bottomN, "bottomN");
        if (err != null) return err;
        return Ok(await _reportService.GetWorstSellingItemsAsync(startDate, endDate, bottomN));
    }

    // ---------------------------------------------------------------
    // STAFF
    // ---------------------------------------------------------------

    // GET /api/reports/staff/sales-performance?startDate=...&endDate=...
    [HttpGet("staff/sales-performance")]
    [ProducesResponseType<List<StaffSalesPerformanceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetStaffPerformance(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetStaffSalesPerformanceAsync(startDate, endDate));
    }

    // ---------------------------------------------------------------
    // DISCOUNTS / REFUNDS / VOIDS
    // ---------------------------------------------------------------

    // GET /api/reports/discounts?startDate=...&endDate=...
    [HttpGet("discounts")]
    [ProducesResponseType<List<DiscountsGivenReportDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetDiscounts(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetDiscountsGivenReportAsync(startDate, endDate));
    }

    // GET /api/reports/refunds?startDate=...&endDate=...
    [HttpGet("refunds")]
    [ProducesResponseType<List<RefundReportItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetRefunds(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetRefundReportAsync(startDate, endDate));
    }

    // GET /api/reports/voids?startDate=...&endDate=...
    [HttpGet("voids")]
    [ProducesResponseType<List<VoidReportItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetVoids(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetVoidReportAsync(startDate, endDate));
    }

    // ---------------------------------------------------------------
    // KITCHEN / RESERVATIONS
    // ---------------------------------------------------------------

    // GET /api/reports/kitchen/timing?startDate=...&endDate=...
    [HttpGet("kitchen/timing")]
    [ProducesResponseType<List<KitchenTimingReportDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetKitchenTiming(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetKitchenTimingReportAsync(startDate, endDate));
    }

    // GET /api/reports/reservations/stats?startDate=...&endDate=...
    [HttpGet("reservations/stats")]
    [ProducesResponseType<ReservationStatsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetReservationStats(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        return Ok(await _reportService.GetReservationStatsAsync(startDate, endDate));
    }

    // ===============================================================
    // ADDITIVE: paged transactions and "with-totals" envelopes.
    // The plain routes above are unchanged.
    // ===============================================================

    private const int MaxRangeDays = 366;
    private const int MaxPageSize = 200;

    private IActionResult? ValidateRange366(DateOnly startDate, DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        if (err != null) return err;
        if (endDate.DayNumber - startDate.DayNumber + 1 > MaxRangeDays)
            return BadRequest(new ErrorDto
            {
                Message = $"The date range must not be longer than {MaxRangeDays} days.",
                Code = "DATE_RANGE_TOO_LARGE"
            });
        return null;
    }

    // GET /api/reports/sales/transactions/paged?startDate=&endDate=&paymentMethod=&staffId=&orderType=
    //     &invoiceNumber=&invoiceMatch=contains|exact&page=1&pageSize=50
    [HttpGet("sales/transactions/paged")]
    [ProducesResponseType<TransactionsPageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetTransactionsPaged(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate,
        [FromQuery] string? paymentMethod, [FromQuery] int? staffId,
        [FromQuery] string? orderType, [FromQuery] string? invoiceNumber,
        [FromQuery] string invoiceMatch = "contains",
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var err = ValidateRange366(startDate, endDate);
        if (err != null) return err;

        if (page < 1)
            return BadRequest(new ErrorDto { Message = "page must be 1 or greater.", Code = "INVALID_PARAMETER" });
        if (pageSize < 1 || pageSize > MaxPageSize)
            return BadRequest(new ErrorDto { Message = $"pageSize must be between 1 and {MaxPageSize}.", Code = "INVALID_PARAMETER" });

        if (!string.IsNullOrWhiteSpace(paymentMethod)
            && !(Enum.TryParse<RMS.Domain.DEntities.PaymentMethod>(paymentMethod, true, out var pm)
                 && Enum.IsDefined(pm)))
            return BadRequest(new ErrorDto { Message = "paymentMethod must be Cash, Card or QR.", Code = "INVALID_PARAMETER" });

        if (!string.IsNullOrWhiteSpace(orderType)
            && !orderType.Equals("DineIn", StringComparison.OrdinalIgnoreCase)
            && !orderType.Equals("Takeaway", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ErrorDto { Message = "orderType must be DineIn or Takeaway.", Code = "INVALID_PARAMETER" });

        var exact = invoiceMatch.Equals("exact", StringComparison.OrdinalIgnoreCase);
        if (!exact && !invoiceMatch.Equals("contains", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ErrorDto { Message = "invoiceMatch must be contains or exact.", Code = "INVALID_PARAMETER" });

        return Ok(await _reportService.GetTransactionsPagedAsync(new TransactionQueryDto
        {
            StartDate = startDate,
            EndDate = endDate,
            PaymentMethod = paymentMethod,
            StaffId = staffId,
            OrderType = orderType,
            InvoiceNumber = invoiceNumber,
            InvoiceExact = exact,
            Page = page,
            PageSize = pageSize
        }));
    }

    // GET /api/reports/sales/trend/with-totals?startDate=...&endDate=...
    [HttpGet("sales/trend/with-totals")]
    [ProducesResponseType<SalesTrendWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSalesTrendWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetSalesTrendWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/sales/by-payment-method/with-totals?startDate=...&endDate=...
    [HttpGet("sales/by-payment-method/with-totals")]
    [ProducesResponseType<PaymentMethodWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSalesByPaymentMethodWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetSalesByPaymentMethodWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/sales/by-category/with-totals?startDate=...&endDate=...
    [HttpGet("sales/by-category/with-totals")]
    [ProducesResponseType<CategoryWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSalesByCategoryWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetSalesByCategoryWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/items/best-selling/with-totals?startDate=...&endDate=...&topN=10
    [HttpGet("items/best-selling/with-totals")]
    [ProducesResponseType<ItemsWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetBestSellingWithTotals(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate, [FromQuery] int topN = 10)
    {
        var err = ValidateDateRange(startDate, endDate) ?? ValidateN(topN, "topN");
        return err ?? Ok(await _reportService.GetBestSellingItemsWithTotalsAsync(startDate, endDate, topN));
    }

    // GET /api/reports/items/worst-selling/with-totals?startDate=...&endDate=...&bottomN=10
    [HttpGet("items/worst-selling/with-totals")]
    [ProducesResponseType<ItemsWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetWorstSellingWithTotals(
        [FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate, [FromQuery] int bottomN = 10)
    {
        var err = ValidateDateRange(startDate, endDate) ?? ValidateN(bottomN, "bottomN");
        return err ?? Ok(await _reportService.GetWorstSellingItemsWithTotalsAsync(startDate, endDate, bottomN));
    }

    // GET /api/reports/staff/sales-performance/with-totals?startDate=...&endDate=...
    [HttpGet("staff/sales-performance/with-totals")]
    [ProducesResponseType<StaffWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetStaffPerformanceWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetStaffSalesPerformanceWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/discounts/with-totals?startDate=...&endDate=...
    [HttpGet("discounts/with-totals")]
    [ProducesResponseType<DiscountsWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetDiscountsWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetDiscountsGivenWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/refunds/with-totals?startDate=...&endDate=...
    [HttpGet("refunds/with-totals")]
    [ProducesResponseType<RefundsWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetRefundsWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetRefundsWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/voids/with-totals?startDate=...&endDate=...
    [HttpGet("voids/with-totals")]
    [ProducesResponseType<VoidsWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetVoidsWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetVoidsWithTotalsAsync(startDate, endDate));
    }

    // GET /api/reports/kitchen/timing/with-totals?startDate=...&endDate=...
    [HttpGet("kitchen/timing/with-totals")]
    [ProducesResponseType<KitchenTimingWithTotalsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetKitchenTimingWithTotals([FromQuery] DateOnly startDate, [FromQuery] DateOnly endDate)
    {
        var err = ValidateDateRange(startDate, endDate);
        return err ?? Ok(await _reportService.GetKitchenTimingWithTotalsAsync(startDate, endDate));
    }
}
