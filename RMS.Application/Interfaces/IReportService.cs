using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IReportService
{
    Task<SalesSummaryDto> GetSalesSummaryAsync(DateOnly date);
    Task<List<SalesTrendPointDto>> GetSalesTrendAsync(DateOnly startDate, DateOnly endDate);
    Task<List<SalesByPaymentMethodDto>> GetSalesByPaymentMethodAsync(DateOnly startDate, DateOnly endDate);
    Task<List<SalesByCategoryDto>> GetSalesByCategoryAsync(DateOnly startDate, DateOnly endDate);
    Task<List<BestSellingItemDto>> GetBestSellingItemsAsync(DateOnly startDate, DateOnly endDate, int topN);
    Task<List<BestSellingItemDto>> GetWorstSellingItemsAsync(DateOnly startDate, DateOnly endDate, int bottomN);
    Task<List<StaffSalesPerformanceDto>> GetStaffSalesPerformanceAsync(DateOnly startDate, DateOnly endDate);

    Task<WeeklySalesDto> GetWeeklySalesAsync(int year, int week);
    Task<MonthlySalesDto> GetMonthlySalesAsync(int year, int month);
    Task<YearlySalesDto> GetYearlySalesAsync(int year);

    Task<List<TransactionRowDto>> GetTransactionsAsync(
        DateOnly startDate, DateOnly endDate, int? menuItemId);

    Task<List<DiscountsGivenReportDto>> GetDiscountsGivenReportAsync(DateOnly startDate, DateOnly endDate);
    Task<List<RefundReportItemDto>> GetRefundReportAsync(DateOnly startDate, DateOnly endDate);
    Task<List<VoidReportItemDto>> GetVoidReportAsync(DateOnly startDate, DateOnly endDate);

    Task<List<KitchenTimingReportDto>> GetKitchenTimingReportAsync(DateOnly startDate, DateOnly endDate);

    Task<ReservationStatsDto> GetReservationStatsAsync(DateOnly startDate, DateOnly endDate);

    Task<DashboardDto> GetDashboardAsync();

    // ---- additive: week by date, paged transactions, "with-totals" envelopes ----
    Task<WeeklySalesDto> GetWeeklySalesByDateAsync(DateOnly date, DayOfWeek weekStartsOn);
    Task<TransactionsPageDto> GetTransactionsPagedAsync(TransactionQueryDto query);

    Task<SalesTrendWithTotalsDto> GetSalesTrendWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<PaymentMethodWithTotalsDto> GetSalesByPaymentMethodWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<CategoryWithTotalsDto> GetSalesByCategoryWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<ItemsWithTotalsDto> GetBestSellingItemsWithTotalsAsync(DateOnly startDate, DateOnly endDate, int topN);
    Task<ItemsWithTotalsDto> GetWorstSellingItemsWithTotalsAsync(DateOnly startDate, DateOnly endDate, int bottomN);
    Task<StaffWithTotalsDto> GetStaffSalesPerformanceWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<DiscountsWithTotalsDto> GetDiscountsGivenWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<RefundsWithTotalsDto> GetRefundsWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<VoidsWithTotalsDto> GetVoidsWithTotalsAsync(DateOnly startDate, DateOnly endDate);
    Task<KitchenTimingWithTotalsDto> GetKitchenTimingWithTotalsAsync(DateOnly startDate, DateOnly endDate);
}
