using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class BillingCalculator : IBillingCalculator
{
    private readonly RMSDbContext _db;

    public BillingCalculator(RMSDbContext db) => _db = db;

    // The one line formula, before discounts: (unit price + modifiers) x quantity. The bill's
    // subtotal, each order line, the cart preview and the receipt all use it.
    public static decimal LineTotal(OrderItem item) =>
        (item.UnitPrice + item.Modifiers.Sum(m => m.PriceAtOrder * m.Quantity)) * item.Quantity;

    public async Task RecalculateDiscountsAsync(int orderId)
    {
        var (order, orderDiscounts) = await LoadForDiscountsAsync(orderId);
        if (order == null) return;

        // Zero out discounts on voided items so they don't contribute to billing.
        foreach (var item in order.OrderItems.Where(oi => oi.IsVoided))
            foreach (var id in item.ItemDiscounts)
                id.AmountApplied = 0;

        var nonVoided = order.OrderItems.Where(oi => !oi.IsVoided).ToList();
        var itemRows = nonVoided.SelectMany(oi => oi.ItemDiscounts).ToList();

        var amounts = DiscountRules.Amounts(nonVoided,
            itemRows.Select(r => new DiscountRow(r.Discount, r.OrderItemID))
                .Concat(orderDiscounts.Select(r => new DiscountRow(r.Discount, null)))
                .ToList());

        for (var i = 0; i < itemRows.Count; i++)
            itemRows[i].AmountApplied = amounts[i];
        for (var i = 0; i < orderDiscounts.Count; i++)
            orderDiscounts[i].AmountApplied = amounts[itemRows.Count + i];

        await _db.SaveChangesAsync();
    }

    public async Task<List<RemovedDiscount>> RemoveIneligibleDiscountsAsync(int orderId)
    {
        var removed = new List<RemovedDiscount>();
        var (order, orderDiscounts) = await LoadForDiscountsAsync(orderId);
        if (order == null) return removed;

        var lines = order.OrderItems.Where(oi => !oi.IsVoided).ToList();

        foreach (var line in lines)
            foreach (var row in line.ItemDiscounts.ToList())
                if (DiscountRules.CheckLines(row.Discount, lines, line) is { } why)
                {
                    removed.Add(new(row.Discount.Name, why.Message, row.AmountApplied, line.OrderItemID));
                    _db.OrderItemDiscounts.Remove(row);
                }

        foreach (var row in orderDiscounts)
            if (DiscountRules.CheckLines(row.Discount, lines, null) is { } why)
            {
                removed.Add(new(row.Discount.Name, why.Message, row.AmountApplied, null));
                _db.OrderDiscounts.Remove(row);
            }

        if (removed.Count > 0) await _db.SaveChangesAsync();
        return removed;
    }

    // The open order with its lines and discounts. Null for a paid order: it is never touched.
    private async Task<(Order? order, List<OrderDiscount> orderDiscounts)> LoadForDiscountsAsync(int orderId)
    {
        var order = await _db.Orders
            .Include(o => o.OrderItems).ThenInclude(oi => oi.Modifiers)
            .Include(o => o.OrderItems).ThenInclude(oi => oi.ItemDiscounts)
                .ThenInclude(id => id.Discount).ThenInclude(d => d.ScopedMenuItems)
            .FirstOrDefaultAsync(o => o.OrderID == orderId);

        if (order == null || order.PaidAt != null) return (null, new());

        var orderDiscounts = await _db.OrderDiscounts
            .Include(od => od.Discount).ThenInclude(d => d.ScopedMenuItems)
            .Where(od => od.OrderID == orderId)
            .OrderBy(od => od.OrderDiscountID)
            .ToListAsync();

        return (order, orderDiscounts);
    }

    public async Task<OrderBillTotals?> CalculateAsync(int orderId)
    {
        var order = await _db.Orders
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Modifiers)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.ItemDiscounts)
            .FirstOrDefaultAsync(o => o.OrderID == orderId);

        if (order == null) return null;

        // Fully-paid orders with a closing snapshot are frozen: report what was charged,
        // not a recomputation with today's tax rate. Legacy paid orders (no snapshot)
        // and open orders keep the live calculation below.
        if (order.PaidAt != null && order.Subtotal.HasValue)
            return await BuildFromSnapshotAsync(order);

        var nonVoidedItems = order.OrderItems.Where(oi => !oi.IsVoided).ToList();

        var subtotal = nonVoidedItems.Sum(LineTotal);

        // Cap each item's discount total at that item's line total.
        var itemDiscountTotal = nonVoidedItems.Sum(oi =>
        {
            return Math.Min(oi.ItemDiscounts.Sum(d => d.AmountApplied), LineTotal(oi));
        });

        // Order discounts apply to the post-item-discount base and are capped at it.
        var orderDiscountBase = subtotal - itemDiscountTotal;
        var rawOrderDiscountTotal = await _db.OrderDiscounts
            .Where(od => od.OrderID == orderId)
            .SumAsync(od => od.AmountApplied);
        var orderDiscountTotal = Math.Min(rawOrderDiscountTotal, orderDiscountBase);

        // An order with its own tax snapshot (TaxName set at creation) keeps that rate for its
        // whole life. Legacy open orders (TaxName null) use the current active rate, as before.
        decimal taxRate;
        string taxName;
        if (order.TaxName != null)
        {
            taxRate = order.TaxRate ?? 0m;
            taxName = order.TaxName;
        }
        else
        {
            var taxSetting = await _db.TaxSettings.FirstOrDefaultAsync(ts => ts.IsActive);
            taxRate = taxSetting?.Rate ?? 0m;
            taxName = taxSetting?.Name ?? "No Tax";
        }

        var taxableAmount = orderDiscountBase - orderDiscountTotal;
        var taxAmount = Math.Round(taxableAmount * taxRate / 100m, 2);

        decimal reservationFee = 0;
        if (order.ReservationID.HasValue)
        {
            var reservation = await _db.Reservations.FindAsync(order.ReservationID.Value);
            reservationFee = reservation?.ReservationFee ?? 0;
        }

        var grandTotal = taxableAmount + taxAmount + reservationFee;

        var paidSoFar = await SumPaidAsync(orderId);

        return new OrderBillTotals
        {
            OrderID = orderId,
            Subtotal = subtotal,
            ItemDiscountTotal = itemDiscountTotal,
            OrderDiscountTotal = orderDiscountTotal,
            TaxableAmount = taxableAmount,
            TaxRate = taxRate,
            TaxAmount = taxAmount,
            ReservationFee = reservationFee,
            GrandTotal = grandTotal,
            PaidSoFar = paidSoFar,
            Remaining = Math.Max(0, grandTotal - paidSoFar),
            TaxSettingName = taxName
        };
    }

    private Task<decimal> SumPaidAsync(int orderId) =>
        _db.Payments
            .Where(p => p.OrderID == orderId &&
                   (p.PaymentStatus == PaymentStatus.Completed ||
                    p.PaymentStatus == PaymentStatus.Refunded))
            .SumAsync(p => p.Amount);

    private async Task<OrderBillTotals> BuildFromSnapshotAsync(Order order)
    {
        var subtotal = order.Subtotal ?? 0m;
        var itemDiscountTotal = order.ItemDiscountTotal ?? 0m;
        var orderDiscountTotal = order.OrderDiscountTotal ?? 0m;
        var taxRate = order.TaxRate ?? 0m;
        var paidSoFar = await SumPaidAsync(order.OrderID);

        // The snapshot doesn't store the tax setting's name; reuse the active one
        // only when its rate still matches what was charged.
        string taxName;
        if (order.TaxName != null)
        {
            taxName = order.TaxName;
        }
        else
        {
            var taxSetting = await _db.TaxSettings.FirstOrDefaultAsync(ts => ts.IsActive);
            taxName = taxSetting != null && taxSetting.Rate == taxRate
                ? taxSetting.Name
                : taxRate == 0m ? "No Tax" : $"Tax {taxRate}%";
        }

        return new OrderBillTotals
        {
            OrderID = order.OrderID,
            Subtotal = subtotal,
            ItemDiscountTotal = itemDiscountTotal,
            OrderDiscountTotal = orderDiscountTotal,
            TaxableAmount = subtotal - itemDiscountTotal - orderDiscountTotal,
            TaxRate = taxRate,
            TaxAmount = order.TaxAmount ?? 0m,
            ReservationFee = order.ReservationFee ?? 0m,
            GrandTotal = order.TotalAmount,
            PaidSoFar = paidSoFar,
            Remaining = Math.Max(0, order.TotalAmount - paidSoFar),
            TaxSettingName = taxName
        };
    }
}
