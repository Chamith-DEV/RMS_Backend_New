using RMS.Application.DTOs;
using RMS.Application.Services;

namespace RMS.Application.Interfaces;

public interface IBillingCalculator
{
    Task<OrderBillTotals?> CalculateAsync(int orderId);
    Task RecalculateDiscountsAsync(int orderId);

    // Removes the discounts an open order no longer qualifies for (items, quantity, minimum order;
    // not dates). The caller writes the audit entries and recalculates.
    Task<List<RemovedDiscount>> RemoveIneligibleDiscountsAsync(int orderId);
}
