using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class ReceiptService : IReceiptService
{
    private readonly RMSDbContext _db;
    private readonly IBillingCalculator _billing;
    private readonly ISettingsService _settings;

    public ReceiptService(RMSDbContext db, IBillingCalculator billing, ISettingsService settings)
    {
        _db = db;
        _billing = billing;
        _settings = settings;
    }

    public async Task<(ReceiptDto? receipt, string? error)> GetReceiptAsync(int paymentId)
    {
        var payment = await _db.Payments
            .Include(p => p.ProcessedByStaff)
            .Include(p => p.CollectedByStaff)
            .FirstOrDefaultAsync(p => p.PaymentID == paymentId);

        if (payment == null)
            return (null, "Payment not found.");

        if (payment.PaymentStatus != PaymentStatus.Completed
            && payment.PaymentStatus != PaymentStatus.Refunded)
            return (null, "Receipt is only available for completed payments.");

        // Load the order with all its items and modifiers
        var order = await _db.Orders
            .Include(o => o.Customer)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.MenuItem)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Modifiers)
                    .ThenInclude(m => m.Modifier)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.ItemDiscounts)
            .FirstOrDefaultAsync(o => o.OrderID == payment.OrderID);

        if (order == null)
            return (null, "Order not found.");

        // Determine order type and table number
        string orderType = order is DineInOrder ? "DineIn" : "Takeaway";
        string? tableNumber = null;
        if (order is DineInOrder dineIn)
        {
            var table = await _db.RestaurantTables.FindAsync(dineIn.TableID);
            tableNumber = table?.TableNumber;
        }

        // Load discounts applied to this order
        var appliedDiscounts = await _db.OrderDiscounts
            .Include(od => od.Discount)
            .Where(od => od.OrderID == payment.OrderID)
            .ToListAsync();

        // Load refunds issued against this specific payment
        var refunds = await _db.Refunds
            .Include(r => r.ApprovedByStaff)
            .Where(r => r.PaymentID == paymentId)
            .ToListAsync();

        var totalRefunded = refunds.Sum(r => r.Amount);

        // Determine split-payment position for this order
        var allOrderPayments = await _db.Payments
            .Where(p => p.OrderID == payment.OrderID)
            .OrderBy(p => p.PaymentDate)
            .ThenBy(p => p.PaymentID)
            .ToListAsync();
        var paymentIndex = allOrderPayments.FindIndex(p => p.PaymentID == paymentId) + 1;
        var splitPaymentCount = allOrderPayments.Count;

        // Build line items — include voided items clearly marked
        var lineItems = order.OrderItems
            .OrderBy(oi => oi.CreatedAt)
            .Select(oi =>
            {
                var gross = BillingCalculator.LineTotal(oi);
                var itemDiscount = oi.IsVoided
                    ? 0m
                    : Math.Min(oi.ItemDiscounts.Sum(d => d.AmountApplied), gross);
                return new ReceiptLineItemDto
            {
                MenuItemName = oi.MenuItem.Name,
                Station = oi.MenuItem.Station.ToString(),
                Quantity = oi.Quantity,
                UnitPrice = oi.UnitPrice,
                LineTotal = oi.IsVoided ? 0m : gross - itemDiscount,
                ItemDiscount = itemDiscount,
                IsVoided = oi.IsVoided,
                Modifiers = oi.Modifiers.Select(m => new ReceiptModifierDto
                {
                    Name = m.Modifier.Name,
                    Quantity = m.Quantity,
                    PriceAtOrder = m.PriceAtOrder
                }).ToList()
                };
            }).ToList();

        // Totals: the billing calculator returns the closing snapshot for fully-paid
        // orders and the live bill for open orders (so a partial-payment receipt shows
        // the real order totals, not a figure derived from that one payment row).
        // Legacy paid orders (PaidAt set, no snapshot) are derived from the payment row.
        decimal subtotal, discountAmount, taxRate, taxAmount, reservationFee, grandTotal;

        var isLegacyPaid = order.PaidAt != null && !order.Subtotal.HasValue;

        if (!isLegacyPaid)
        {
            var totals = await _billing.CalculateAsync(order.OrderID);
            if (totals == null)
                return (null, "Order not found.");

            subtotal = totals.Subtotal;
            discountAmount = totals.ItemDiscountTotal + totals.OrderDiscountTotal;
            taxRate = totals.TaxRate;
            taxAmount = totals.TaxAmount;
            reservationFee = totals.ReservationFee;
            grandTotal = totals.GrandTotal;
        }
        else
        {
            subtotal = payment.Amount + payment.DiscountAmount - payment.TaxAmount - payment.ReservationFee;
            discountAmount = payment.DiscountAmount;
            var taxableBase = payment.Amount - payment.TaxAmount - payment.ReservationFee;
            taxRate = taxableBase > 0
                ? Math.Round(payment.TaxAmount / taxableBase * 100m, 2) : 0m;
            taxAmount = payment.TaxAmount;
            reservationFee = payment.ReservationFee;
            grandTotal = payment.Amount;
        }

        // All receipts for a split order share the same invoice number (from the order).
        var invoiceNumber = order.InvoiceNumber;

        var amountPaidToDate = allOrderPayments
            .Take(paymentIndex)
            .Where(p => p.PaymentStatus == PaymentStatus.Completed
                     || p.PaymentStatus == PaymentStatus.Refunded)
            .Sum(p => p.Amount);
        var remainingBalance = Math.Max(0m, grandTotal - amountPaidToDate);

        var receipt = new ReceiptDto
        {
            ReceiptID = payment.PaymentID,
            InvoiceNumber = invoiceNumber,
            IssuedAt = payment.PaymentDate,
            RestaurantName = (await _settings.GetCurrentAsync()).RestaurantName,

            DailyOrderNumber = order.DailyOrderNumber,
            OrderBusinessDate = order.OrderBusinessDate,

            OrderID = order.OrderID,
            OrderType = orderType,
            TableNumber = tableNumber,
            OrderDateTime = order.OrderDateTime,
            CustomerName = order.Customer?.Name,

            ProcessedByStaffName = payment.ProcessedByStaff.Name,
            CollectedByStaffName = payment.CollectedByStaff?.Name,

            LineItems = lineItems,

            Subtotal = subtotal,
            DiscountAmount = discountAmount,
            TaxRate = taxRate,
            TaxAmount = taxAmount,
            ReservationFee = reservationFee,
            GrandTotal = grandTotal,

            Discounts = appliedDiscounts.Select(od => new ReceiptDiscountDto
            {
                Name = od.Discount.Name,
                AmountApplied = od.AmountApplied
            }).ToList(),

            PaymentMethod = payment.PaymentMethod.ToString(),
            PaymentStatus = payment.PaymentStatus.ToString(),

            Refunds = refunds.Select(r => new ReceiptRefundDto
            {
                RefundID = r.RefundID,
                Amount = r.Amount,
                Reason = r.Reason,
                ApprovedByStaffName = r.ApprovedByStaff.Name,
                RefundDate = r.RefundDate
            }).ToList(),

            TotalRefunded = totalRefunded,
            NetPaid = payment.Amount - totalRefunded,

            PaymentAmount = payment.Amount,
            SplitPaymentCount = splitPaymentCount,
            SplitPaymentIndex = paymentIndex,
            AmountPaidToDate = amountPaidToDate,
            RemainingBalance = remainingBalance,
            OrderFullyPaid = order.PaidAt != null && remainingBalance <= 0m
        };

        return (receipt, null);
    }
}