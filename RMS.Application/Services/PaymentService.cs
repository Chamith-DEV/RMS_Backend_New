using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class PaymentService : IPaymentService
{
    private readonly RMSDbContext _db;
    private readonly IInvoiceNumberService _invoiceNumberService;
    private readonly IBillingCalculator _billing;
    private readonly IBusinessClock _clock;
    private readonly IAuditService _audit;

    public PaymentService(RMSDbContext db, IInvoiceNumberService invoiceNumberService,
        IBillingCalculator billing, IBusinessClock clock, IAuditService audit, ICashTenderMemory tenders)
    {
        _tenders = tenders;
        _db = db;
        _invoiceNumberService = invoiceNumberService;
        _billing = billing;
        _clock = clock;
        _audit = audit;
    }

    private readonly ICashTenderMemory _tenders;

    // Small read used only when a discount is REMOVED (rare path), to describe what was removed.
    private async Task<string> DiscountDescriptionAsync(int discountId)
    {
        var d = await _db.Discounts.AsNoTracking()
            .Where(x => x.DiscountID == discountId)
            .Select(x => new { x.Name, x.DiscountType, x.Value })
            .FirstOrDefaultAsync();
        return d == null ? $"discount #{discountId}" : $"{d.Name} ({DescribeValue(d.DiscountType, d.Value)})";
    }

    private static string DescribeValue(DiscountType type, decimal value) =>
        type == DiscountType.Percentage ? $"{AuditEntry.Money(value)}%" : AuditEntry.Money(value);

    public const string ShiftRequiredMessage = "Open a shift before taking payments.";
    public const string ConflictMessage =
        "Another payment on this order was being processed at the same time. Please retry.";

    // Takes an exclusive row lock on the order for the rest of the current transaction.
    // Returns false when the order does not exist.
    private async Task<bool> LockOrderAsync(int orderId)
    {
        var locked = await _db.Database
            .SqlQuery<int>($"SELECT OrderID AS Value FROM Orders WITH (UPDLOCK, ROWLOCK) WHERE OrderID = {orderId}")
            .ToListAsync();
        return locked.Count > 0;
    }

    // Loads the order after the lock is held. The tracker is cleared first so no copy read
    // before the lock can be returned in place of the current database values.
    private Task<Order?> LoadOrderFreshAsync(int orderId)
    {
        _db.ChangeTracker.Clear();
        return _db.Orders.FirstOrDefaultAsync(o => o.OrderID == orderId);
    }

    // Returns an error message when a collector id is given but no such staff member exists.
    private async Task<string?> CheckCollectedByAsync(int? collectedByStaffId)
    {
        if (!collectedByStaffId.HasValue) return null;
        var exists = await _db.Staff.AnyAsync(s => s.StaffID == collectedByStaffId.Value);
        return exists ? null : $"Staff member {collectedByStaffId.Value} not found.";
    }

    private static bool IsDeadlock(Exception ex)
    {
        for (Exception? e = ex; e != null; e = e.InnerException)
            if (e is Microsoft.Data.SqlClient.SqlException { Number: 1205 }) return true;
        return false;
    }

    // The staff member's currently open cashier shift, or null if none.
    private Task<CashierShift?> GetOpenShiftAsync(int staffID) =>
        _db.CashierShifts.FirstOrDefaultAsync(
            s => s.StaffID == staffID && s.Status == ShiftStatus.Open);

    private static bool IsCashier(string? role) =>
        string.Equals(role, "Cashier", StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------
    // DISCOUNT HELPERS (the rules themselves are in DiscountRules)
    // ---------------------------------------------------------------

    private static ErrorDto Refused(string message, string code = "DISCOUNT_NOT_APPLICABLE") =>
        new() { Message = message, Code = code };

    private static ErrorDto Cancelled() => Refused(OrderService.CancelledMessage, "ORDER_CANCELLED");

    // The open order as the rules see it. Read after the lock when it decides an apply.
    private async Task<DiscountSituation?> LoadSituationAsync(int orderId)
    {
        var totals = await _billing.CalculateAsync(orderId);
        if (totals == null) return null;

        var lines = await _db.OrderItems.AsNoTracking()
            .Include(oi => oi.Modifiers)
            .Where(oi => oi.OrderID == orderId && !oi.IsVoided)
            .ToListAsync();

        var itemRows = await _db.OrderItemDiscounts.AsNoTracking()
            .Include(r => r.Discount).ThenInclude(d => d.ScopedMenuItems)
            .Where(r => r.OrderItem.OrderID == orderId && !r.OrderItem.IsVoided)
            .ToListAsync();

        var orderRows = await _db.OrderDiscounts.AsNoTracking()
            .Include(r => r.Discount).ThenInclude(d => d.ScopedMenuItems)
            .Where(r => r.OrderID == orderId)
            .OrderBy(r => r.OrderDiscountID)
            .ToListAsync();

        return new DiscountSituation(lines,
            itemRows.Select(r => new DiscountRow(r.Discount, r.OrderItemID))
                .Concat(orderRows.Select(r => new DiscountRow(r.Discount, null)))
                .ToList(),
            totals.TaxRate, totals.ReservationFee, totals.PaidSoFar);
    }

    // Before money is taken: a discount the order no longer qualifies for comes off, the totals are
    // redone and the cashier is told. Null when every discount still qualifies (nothing changes).
    private async Task<string?> DropIneligibleAsync(int orderId)
    {
        var removed = await _billing.RemoveIneligibleDiscountsAsync(orderId);
        if (removed.Count == 0) return null;

        DiscountAudit.RecordRemoved(_audit, orderId, removed, "payment");
        await _db.SaveChangesAsync();
        await _billing.RecalculateDiscountsAsync(orderId);

        var totals = (await _billing.CalculateAsync(orderId))!;
        var due = totals.PaidSoFar > 0
            ? $"LKR {AuditEntry.Money(totals.GrandTotal)}, LKR {AuditEntry.Money(totals.Remaining)} still to pay"
            : $"LKR {AuditEntry.Money(totals.GrandTotal)}";

        return $"No payment was taken. Removed from the bill: {string.Join(" ", removed)} " +
               $"The new total is {due}. Check it and take the payment again.";
    }

    // ---------------------------------------------------------------
    // BILL PREVIEW — now auto-calculates tax from the active TaxSetting
    // ---------------------------------------------------------------

    public async Task<(BillPreviewDto? bill, string? error)> GetBillPreviewAsync(int orderId)
    {
        // Read-only: discount amounts are kept current by the endpoints that change the order.
        var totals = await _billing.CalculateAsync(orderId);
        if (totals == null) return (null, "Order not found.");

        var appliedDiscounts = await _db.OrderDiscounts
            .Include(od => od.Discount)
            .Where(od => od.OrderID == orderId)
            .ToListAsync();

        var itemDiscounts = await _db.OrderItemDiscounts
            .Include(id => id.Discount)
            .Include(id => id.OrderItem).ThenInclude(oi => oi.MenuItem)
            .Where(id => id.OrderItem.OrderID == orderId && !id.OrderItem.IsVoided)
            .OrderBy(id => id.OrderItemID)
            .ThenBy(id => id.OrderItemDiscountID)
            .ToListAsync();

        return (new BillPreviewDto
        {
            OrderID = orderId,
            Subtotal = totals.Subtotal,
            DiscountAmount = totals.ItemDiscountTotal + totals.OrderDiscountTotal,
            TaxRate = totals.TaxRate,
            TaxAmount = totals.TaxAmount,
            ReservationFee = totals.ReservationFee,
            GrandTotal = totals.GrandTotal,
            TotalAlreadyPaid = totals.PaidSoFar,
            RemainingAmount = totals.Remaining,
            TaxSettingName = totals.TaxSettingName,
            AppliedDiscounts = appliedDiscounts.Select(od => new AppliedDiscountDto
            {
                DiscountID = od.DiscountID,
                Name = od.Discount.Name,
                AmountApplied = od.AmountApplied,
                OrderDiscountID = od.OrderDiscountID
            }).ToList(),
            ItemDiscounts = itemDiscounts.Select(id => new AppliedItemDiscountDto
            {
                OrderItemDiscountID = id.OrderItemDiscountID,
                OrderItemID = id.OrderItemID,
                MenuItemName = id.OrderItem.MenuItem.Name,
                DiscountID = id.DiscountID,
                Name = id.Discount.Name,
                AmountApplied = id.AmountApplied
            }).ToList()
        }, null);
    }

    // ---------------------------------------------------------------
    // AVAILABLE DISCOUNTS
    // ---------------------------------------------------------------

    public async Task<List<PaymentSummaryDto>> GetOrderPaymentsAsync(int orderId)
    {
        var payments = await _db.Payments
            .AsNoTracking()
            .Where(p => p.OrderID == orderId)
            .Select(p => new
            {
                p.PaymentID,
                p.Amount,
                p.PaymentMethod,
                p.PaymentStatus,
                InvoiceNumber = p.Order.InvoiceNumber,
                p.PaymentDate,
                StaffName = p.ProcessedByStaff.Name
            })
            .OrderBy(p => p.PaymentDate).ThenBy(p => p.PaymentID)
            .ToListAsync();

        if (payments.Count == 0) return new();

        var ids = payments.Select(p => p.PaymentID).ToList();
        var refunded = await _db.Refunds
            .AsNoTracking()
            .Where(r => ids.Contains(r.PaymentID))
            .GroupBy(r => r.PaymentID)
            .Select(g => new { PaymentID = g.Key, Total = g.Sum(r => r.Amount) })
            .ToDictionaryAsync(x => x.PaymentID, x => x.Total);

        return payments.Select(p =>
        {
            var totalRefunded = refunded.GetValueOrDefault(p.PaymentID);
            return new PaymentSummaryDto
            {
                PaymentID = p.PaymentID,
                Amount = p.Amount,
                PaymentMethod = p.PaymentMethod.ToString(),
                PaymentStatus = p.PaymentStatus.ToString(),
                InvoiceNumber = p.InvoiceNumber,
                PaymentDate = p.PaymentDate,
                ProcessedByStaffName = p.StaffName,
                TotalRefunded = totalRefunded,
                RefundableAmount = Math.Max(0m, p.Amount - totalRefunded)
            };
        }).ToList();
    }

    public async Task<List<AvailableDiscountDto>> GetAvailableDiscountsAsync(int orderId, int? orderItemId = null)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.OrderID == orderId);
        if (order == null || order.PaidAt != null || order.CancelledAt != null) return new();

        var situation = await LoadSituationAsync(orderId);
        if (situation == null) return new();

        OrderItem? line = null;
        if (orderItemId.HasValue)
        {
            line = situation.Lines.FirstOrDefault(l => l.OrderItemID == orderItemId.Value);
            if (line == null) return new();
        }

        var today = _clock.CurrentBusinessDate();
        var candidates = await _db.Discounts.AsNoTracking()
            .Include(d => d.ScopedMenuItems)
            .Where(d => d.IsActive)
            .OrderBy(d => d.Name)
            .ToListAsync();

        // Inactive and out-of-date ones are left out; the rest say why they cannot be used.
        return candidates
            .Where(d => DiscountRules.CheckOffer(d, today) == null)
            .Select(d =>
            {
                var refused = DiscountRules.Evaluate(situation, d, line, today);
                return new AvailableDiscountDto
                {
                    DiscountID = d.DiscountID,
                    Name = d.Name,
                    DiscountCategory = d.DiscountCategory.ToString(),
                    DiscountType = d.DiscountType.ToString(),
                    Value = d.Value,
                    Available = refused == null,
                    UnavailableCode = refused?.Code,
                    UnavailableReason = refused?.Message
                };
            })
            .OrderByDescending(d => d.Available)
            .ToList();
    }

    // ---------------------------------------------------------------
    // APPLY DISCOUNT
    // ---------------------------------------------------------------

    public Task<(BillPreviewDto? bill, ErrorDto? error)> ApplyDiscountAsync(
        int orderId, ApplyDiscountDto dto, int staffID) =>
        ApplyAsync(orderId, null, dto.DiscountID, staffID);

    public async Task<(BillPreviewDto? bill, ErrorDto? error)> ApplyItemDiscountAsync(
        int orderItemId, ApplyDiscountDto dto, int staffID)
    {
        // The order id is needed to take the lock; everything is read again once it is held.
        var orderId = await _db.OrderItems.AsNoTracking()
            .Where(oi => oi.OrderItemID == orderItemId)
            .Select(oi => (int?)oi.OrderID)
            .FirstOrDefaultAsync();
        if (orderId == null)
            return (null, Refused("Order item not found."));

        return await ApplyAsync(orderId.Value, orderItemId, dto.DiscountID, staffID);
    }

    // The one apply path, for a whole order (orderItemId null) or a single item.
    private async Task<(BillPreviewDto? bill, ErrorDto? error)> ApplyAsync(
        int orderId, int? orderItemId, int discountId, int staffID)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // Lock first, then read: a payment that closes the order cannot slip in between.
            if (!await LockOrderAsync(orderId))
                return (null, Refused("Order not found."));

            var order = await LoadOrderFreshAsync(orderId);
            if (order == null)
                return (null, Refused("Order not found."));
            if (order.CancelledAt != null)
                return (null, Cancelled());
            if (order.PaidAt != null)
                return (null, Refused("Cannot apply a discount to a fully-paid order.", "ORDER_ALREADY_PAID"));

            var situation = (await LoadSituationAsync(orderId))!;

            OrderItem? line = null;
            if (orderItemId.HasValue)
            {
                line = situation.Lines.FirstOrDefault(l => l.OrderItemID == orderItemId.Value);
                if (line == null)
                    return (null, Refused("Cannot apply a discount to a voided item."));
            }

            var discount = await _db.Discounts.AsNoTracking()
                .Include(d => d.ScopedMenuItems)
                .FirstOrDefaultAsync(d => d.DiscountID == discountId);
            if (discount == null)
                return (null, Refused("Discount not found."));

            var refused = DiscountRules.Evaluate(situation, discount, line, _clock.CurrentBusinessDate());
            if (refused != null)
                return (null, refused);

            // The recalculation sets the amount of the new row.
            OrderDiscount? orderRow = null;
            OrderItemDiscount? itemRow = null;
            if (line == null)
                _db.OrderDiscounts.Add(orderRow = new OrderDiscount
                {
                    OrderID = orderId, DiscountID = discountId,
                    AppliedByStaffID = staffID, AppliedAt = DateTime.UtcNow
                });
            else
                _db.OrderItemDiscounts.Add(itemRow = new OrderItemDiscount
                {
                    OrderItemID = line.OrderItemID, DiscountID = discountId,
                    AppliedByStaffID = staffID, AppliedAt = DateTime.UtcNow
                });

            await _db.SaveChangesAsync();
            await _billing.RecalculateDiscountsAsync(orderId);
            var amount = orderRow?.AmountApplied ?? itemRow!.AmountApplied;

            var what = $"{discount.Name} ({DescribeValue(discount.DiscountType, discount.Value)})";
            _audit.Record(new AuditEntry(AuditActions.DiscountApplied,
                line == null ? "Order" : "OrderItem", line?.OrderItemID ?? orderId,
                line == null
                    ? $"Applied {what} to order #{orderId}: {AuditEntry.Money(amount)}"
                    : $"Applied {what} to an item on order #{orderId}: {AuditEntry.Money(amount)}")
            {
                Details = AuditEntry.D(("scope", line == null ? "order" : "item"), ("discount", discount.Name),
                    ("type", discount.DiscountType.ToString()), ("value", discount.Value), ("amount", amount)),
                CorrelationType = "Order", CorrelationId = orderId
            });
            await _db.SaveChangesAsync();

            var totals = await _billing.CalculateAsync(orderId);
            if (totals != null && totals.PaidSoFar > totals.GrandTotal)
            {
                await tx.RollbackAsync();
                return (null, Refused(DiscountRules.ExceedsPaidMessage, "DISCOUNT_EXCEEDS_PAID_AMOUNT"));
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        var (bill, error) = await GetBillPreviewAsync(orderId);
        return (bill, error == null ? null : Refused(error));
    }

    public async Task<(bool success, string? error)> RemoveDiscountAsync(int orderDiscountId)
    {
        // The order id is needed to take the lock; everything is read again once it is held.
        var orderId = await _db.OrderDiscounts.AsNoTracking()
            .Where(od => od.OrderDiscountID == orderDiscountId)
            .Select(od => (int?)od.OrderID)
            .FirstOrDefaultAsync();
        if (orderId == null)
            return (false, "Applied discount not found.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            if (!await LockOrderAsync(orderId.Value))
                return (false, "Applied discount not found.");

            _db.ChangeTracker.Clear();
            var orderDiscount = await _db.OrderDiscounts.FindAsync(orderDiscountId);
            if (orderDiscount == null)
                return (false, "Applied discount not found.");

            var order = await _db.Orders.FindAsync(orderId.Value);
            if (order?.CancelledAt != null)
                return (false, OrderService.CancelledMessage);

            if (order?.PaidAt != null)
                return (false, "Cannot remove a discount from a fully-paid order.");

            var removedText = await DiscountDescriptionAsync(orderDiscount.DiscountID);
            _db.OrderDiscounts.Remove(orderDiscount);
            _audit.Record(new AuditEntry(AuditActions.DiscountRemoved, "Order", orderId.Value,
                $"Removed {removedText} from order #{orderId.Value}: {AuditEntry.Money(orderDiscount.AmountApplied)}")
            {
                Details = AuditEntry.D(("scope", "order"), ("discount", removedText),
                    ("amount", orderDiscount.AmountApplied)),
                CorrelationType = "Order", CorrelationId = orderId.Value
            });
            await _db.SaveChangesAsync();
            await _billing.RecalculateDiscountsAsync(orderId.Value);

            var totals = await _billing.CalculateAsync(orderId.Value);
            if (totals != null && totals.PaidSoFar > totals.GrandTotal)
            {
                await tx.RollbackAsync();
                return (false, "Cannot remove discount: the amount already paid exceeds the new order total.");
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return (true, null);
    }

    public async Task<(bool success, string? error)> RemoveItemDiscountAsync(int orderItemDiscountId)
    {
        // The order id is needed to take the lock; everything is read again once it is held.
        var orderId = await _db.OrderItemDiscounts.AsNoTracking()
            .Where(id => id.OrderItemDiscountID == orderItemDiscountId)
            .Select(id => (int?)id.OrderItem.OrderID)
            .FirstOrDefaultAsync();
        if (orderId == null)
            return (false, "Applied item discount not found.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            if (!await LockOrderAsync(orderId.Value))
                return (false, "Applied item discount not found.");

            _db.ChangeTracker.Clear();
            var itemDiscount = await _db.OrderItemDiscounts
                .Include(id => id.OrderItem).ThenInclude(oi => oi.Order)
                .FirstOrDefaultAsync(id => id.OrderItemDiscountID == orderItemDiscountId);

            if (itemDiscount == null)
                return (false, "Applied item discount not found.");

            var order = itemDiscount.OrderItem.Order;
            if (order.CancelledAt != null)
                return (false, OrderService.CancelledMessage);

            if (order.PaidAt != null)
                return (false, "Cannot remove a discount from a fully-paid order.");

            var removedItemText = await DiscountDescriptionAsync(itemDiscount.DiscountID);
            _db.OrderItemDiscounts.Remove(itemDiscount);
            _audit.Record(new AuditEntry(AuditActions.DiscountRemoved, "OrderItem", itemDiscount.OrderItemID,
                $"Removed {removedItemText} from an item on order #{orderId.Value}: {AuditEntry.Money(itemDiscount.AmountApplied)}")
            {
                Details = AuditEntry.D(("scope", "item"), ("discount", removedItemText),
                    ("amount", itemDiscount.AmountApplied)),
                CorrelationType = "Order", CorrelationId = orderId.Value
            });
            await _db.SaveChangesAsync();
            await _billing.RecalculateDiscountsAsync(orderId.Value);

            var totals = await _billing.CalculateAsync(orderId.Value);
            if (totals != null && totals.PaidSoFar > totals.GrandTotal)
            {
                await tx.RollbackAsync();
                return (false, "Cannot remove discount: the amount already paid exceeds the new order total.");
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return (true, null);
    }

    // ---------------------------------------------------------------
    // PROCESS PAYMENT — charges the REMAINING balance and closes the order
    // ---------------------------------------------------------------

    public async Task<(PaymentDto? payment, string? error, string? code)> ProcessPaymentAsync(
        int orderId, ProcessPaymentDto dto, int staffID, string? role)
    {
        if (!Enum.TryParse<PaymentMethod>(dto.PaymentMethod, ignoreCase: true, out var method)
            || !Enum.IsDefined(method))
            return (null, "Invalid payment method. Use Cash, Card, or QR.", null);

        var collectorError = await CheckCollectedByAsync(dto.CollectedByStaffID);
        if (collectorError != null)
            return (null, collectorError, null);

        // Cheap shape checks run before the transaction; amounts vs the bill run inside it.
        var shape = PaymentRules.CheckAmountShape(dto.Amount, required: false)
                    ?? PaymentRules.CheckTenderedShape(method, dto.AmountTendered);
        if (shape != null)
            return (null, shape.Message, shape.Code);

        // Atomic: order row lock + invoice number allocation + payment row commit or roll back together.
        await using var tx = await _db.Database.BeginTransactionAsync();
        int paymentId = 0;
        bool receiptQueued;
        decimal changeDue;
        try
        {
            // Lock first: nothing that decides the amount may be read before this.
            if (!await LockOrderAsync(orderId))
                return (null, "Order not found.", null);

            var order = await LoadOrderFreshAsync(orderId);
            if (order == null)
                return (null, "Order not found.", null);

            if (order.CancelledAt != null)
                return (null, OrderService.CancelledMessage, null);

            if (order.PaidAt != null)
                return (null, PaymentRules.AlreadyPaidMessage, null);

            var removedNotice = await DropIneligibleAsync(orderId);
            if (removedNotice != null)
            {
                await tx.CommitAsync();   // the removal stays; no payment is recorded
                return (null, removedNotice, DiscountRules.RemovedAtPaymentCode);
            }

            var totals = await _billing.CalculateAsync(orderId);
            if (totals == null) return (null, "Order not found.", null);

            var decision = PaymentRules.Evaluate(
                method, PaymentMode.Full, dto.Amount, dto.AmountTendered, totals);
            if (!decision.Accepted)
                return (null, decision.Message, decision.Code);
            changeDue = decision.ChangeDue;

            var openShift = await GetOpenShiftAsync(staffID);
            if (openShift == null && IsCashier(role))
                return (null, ShiftRequiredMessage, null);

            if (string.IsNullOrEmpty(order.InvoiceNumber))
                order.InvoiceNumber = await _invoiceNumberService.GetNextAsync();

            var payment = new Payment
            {
                OrderID = orderId,
                ProcessedByStaffID = staffID,
                CollectedByStaffID = dto.CollectedByStaffID,
                Amount = decision.AmountApplied,
                TaxAmount = totals.TaxAmount,
                DiscountAmount = totals.ItemDiscountTotal + totals.OrderDiscountTotal,
                ReservationFee = totals.ReservationFee,
                PaymentMethod = method,
                PaymentStatus = PaymentStatus.Completed,
                PaymentDate = DateTime.UtcNow,
                ShiftID = openShift?.ShiftID
            };

            _db.Payments.Add(payment);
            // Server printing: the receipt job is saved with the payment, or not at all.
            receiptQueued = await PrintQueue.AddReceiptAsync(_db, payment, staffID);

            order.PaidAt = DateTime.UtcNow;
            order.TotalAmount = totals.GrandTotal;
            order.Subtotal = totals.Subtotal;
            order.ItemDiscountTotal = totals.ItemDiscountTotal;
            order.OrderDiscountTotal = totals.OrderDiscountTotal;
            order.TaxRate = totals.TaxRate;
            order.TaxName = totals.TaxSettingName;
            order.TaxAmount = totals.TaxAmount;
            order.ReservationFee = totals.ReservationFee;

            // Free the table for dine-in
            var dineIn = await _db.DineInOrders.FindAsync(orderId);
            if (dineIn != null)
            {
                var table = await _db.RestaurantTables.FindAsync(dineIn.TableID);
                if (table != null)
                    table.Status = TableStatus.Cleaning;
            }

            // Complete the reservation if this order came from a check-in
            if (order.ReservationID.HasValue)
            {
                var reservation = await _db.Reservations.FindAsync(order.ReservationID.Value);
                if (reservation != null && reservation.Status == ReservationStatus.CheckedIn)
                    reservation.Status = ReservationStatus.Completed;
            }

            // Tier A, anchored to the (known) order so no second save is needed on this hot path.
            _audit.Record(new AuditEntry(AuditActions.PaymentTaken, "Order", orderId,
                $"Payment of {AuditEntry.Money(payment.Amount)} ({method}) taken for order #{orderId}")
            {
                Details = AuditEntry.D(("amount", payment.Amount), ("method", method.ToString()),
                    ("collectedByStaffId", dto.CollectedByStaffID), ("closesOrder", true),
                    ("shiftId", payment.ShiftID)),
                CorrelationType = "Order", CorrelationId = orderId
            });
            await _db.SaveChangesAsync();
            // Before the commit: the print worker cannot see the receipt job until then.
            paymentId = payment.PaymentID;
            if (method == PaymentMethod.Cash && dto.AmountTendered is { } received)
                _tenders.Remember(paymentId, received, changeDue);
            await tx.CommitAsync();
        }
        catch (Exception ex) when (IsDeadlock(ex))
        {
            _tenders.Forget(paymentId);
            // SQL Server already rolled the transaction back when it chose us as the victim.
            return (null, ConflictMessage, null);
        }
        catch
        {
            _tenders.Forget(paymentId);
            await tx.RollbackAsync();
            throw;
        }

        var result = await LoadPaymentDtoAsync(paymentId, true, 0m, changeDue);
        if (result != null) result.ReceiptQueued = receiptQueued;
        return (result, null, null);
    }

    // ---------------------------------------------------------------
    // PROCESS PARTIAL PAYMENT — records a specified amount; closes the
    // order when PaidSoFar + amount >= GrandTotal
    // ---------------------------------------------------------------

    public async Task<(PaymentDto? payment, string? error, string? code)> ProcessPartialPaymentAsync(
        int orderId, ProcessPartialPaymentDto dto, int staffID, string? role)
    {
        // Money has 2 decimal places: a positive amount with more is rejected, never rounded.
        var amountShape = PaymentRules.CheckAmountShape(dto.Amount, required: true);
        if (amountShape != null)
            return (null, amountShape.Message, amountShape.Code);

        var collectorError = await CheckCollectedByAsync(dto.CollectedByStaffID);
        if (collectorError != null)
            return (null, collectorError, null);

        if (!Enum.TryParse<PaymentMethod>(dto.PaymentMethod, ignoreCase: true, out var method)
            || !Enum.IsDefined(method))
            return (null, "Invalid payment method. Use Cash, Card, or QR.", null);

        var tenderedShape = PaymentRules.CheckTenderedShape(method, dto.AmountTendered);
        if (tenderedShape != null)
            return (null, tenderedShape.Message, tenderedShape.Code);

        // Atomic: order row lock + invoice number allocation + payment row commit or roll back together.
        await using var tx = await _db.Database.BeginTransactionAsync();
        int paymentId = 0;
        bool receiptQueued;
        bool closesOrder;
        decimal remainingAfter;
        decimal changeDue;
        try
        {
            // Lock first: nothing that decides the amount may be read before this.
            if (!await LockOrderAsync(orderId))
                return (null, "Order not found.", null);

            var order = await LoadOrderFreshAsync(orderId);
            if (order == null)
                return (null, "Order not found.", null);

            if (order.CancelledAt != null)
                return (null, OrderService.CancelledMessage, null);

            if (order.PaidAt != null)
                return (null, PaymentRules.AlreadyPaidMessage, null);

            var removedNotice = await DropIneligibleAsync(orderId);
            if (removedNotice != null)
            {
                await tx.CommitAsync();   // the removal stays; no payment is recorded
                return (null, removedNotice, DiscountRules.RemovedAtPaymentCode);
            }

            var totals = await _billing.CalculateAsync(orderId);
            if (totals == null) return (null, "Order not found.", null);

            var decision = PaymentRules.Evaluate(
                method, PaymentMode.Partial, dto.Amount, dto.AmountTendered, totals);
            if (!decision.Accepted)
                return (null, decision.Message, decision.Code);

            var amount = decision.AmountApplied;
            closesOrder = decision.ClosesOrder;
            remainingAfter = decision.RemainingAfter;
            changeDue = decision.ChangeDue;

            var openShift = await GetOpenShiftAsync(staffID);
            if (openShift == null && IsCashier(role))
                return (null, ShiftRequiredMessage, null);

            if (string.IsNullOrEmpty(order.InvoiceNumber))
                order.InvoiceNumber = await _invoiceNumberService.GetNextAsync();

            var payment = new Payment
            {
                OrderID = orderId,
                ProcessedByStaffID = staffID,
                CollectedByStaffID = dto.CollectedByStaffID,
                Amount = amount,
                // Only the closing payment carries the full tax/discount/fee so
                // report sums stay accurate (intermediate payments store 0).
                TaxAmount = closesOrder ? totals.TaxAmount : 0m,
                DiscountAmount = closesOrder ? (totals.ItemDiscountTotal + totals.OrderDiscountTotal) : 0m,
                ReservationFee = closesOrder ? totals.ReservationFee : 0m,
                PaymentMethod = method,
                PaymentStatus = PaymentStatus.Completed,
                PaymentDate = DateTime.UtcNow,
                ShiftID = openShift?.ShiftID
            };

            _db.Payments.Add(payment);
            // Server printing: the receipt job is saved with the payment, or not at all.
            receiptQueued = await PrintQueue.AddReceiptAsync(_db, payment, staffID);

            if (closesOrder)
            {
                order.PaidAt = DateTime.UtcNow;
                order.TotalAmount = totals.GrandTotal;
                order.Subtotal = totals.Subtotal;
                order.ItemDiscountTotal = totals.ItemDiscountTotal;
                order.OrderDiscountTotal = totals.OrderDiscountTotal;
                order.TaxRate = totals.TaxRate;
                order.TaxName = totals.TaxSettingName;
                order.TaxAmount = totals.TaxAmount;
                order.ReservationFee = totals.ReservationFee;

                var dineIn = await _db.DineInOrders.FindAsync(orderId);
                if (dineIn != null)
                {
                    var table = await _db.RestaurantTables.FindAsync(dineIn.TableID);
                    if (table != null)
                        table.Status = TableStatus.Cleaning;
                }

                if (order.ReservationID.HasValue)
                {
                    var reservation = await _db.Reservations.FindAsync(order.ReservationID.Value);
                    if (reservation != null && reservation.Status == ReservationStatus.CheckedIn)
                        reservation.Status = ReservationStatus.Completed;
                }
            }

            _audit.Record(new AuditEntry(AuditActions.PaymentPartial, "Order", orderId,
                $"{(closesOrder ? "Final payment" : "Partial payment")} of {AuditEntry.Money(amount)} ({method}) " +
                $"for order #{orderId}")
            {
                Details = AuditEntry.D(("amount", amount), ("method", method.ToString()),
                    ("collectedByStaffId", dto.CollectedByStaffID), ("closesOrder", closesOrder),
                    ("remainingAfter", remainingAfter), ("shiftId", payment.ShiftID)),
                CorrelationType = "Order", CorrelationId = orderId
            });
            await _db.SaveChangesAsync();
            // Before the commit: the print worker cannot see the receipt job until then.
            paymentId = payment.PaymentID;
            if (method == PaymentMethod.Cash && dto.AmountTendered is { } received)
                _tenders.Remember(paymentId, received, changeDue);
            await tx.CommitAsync();
        }
        catch (Exception ex) when (IsDeadlock(ex))
        {
            _tenders.Forget(paymentId);
            return (null, ConflictMessage, null);
        }
        catch
        {
            _tenders.Forget(paymentId);
            await tx.RollbackAsync();
            throw;
        }

        var result = await LoadPaymentDtoAsync(paymentId, closesOrder, remainingAfter, changeDue);
        if (result != null) result.ReceiptQueued = receiptQueued;
        return (result, null, null);
    }

    // ---------------------------------------------------------------
    // REFUND
    // ---------------------------------------------------------------

    public async Task<(RefundDto? refund, string? error)> CreateRefundAsync(
        CreateRefundDto dto, int staffID, string? role)
    {
        if (dto.Amount <= 0)
            return (null, "Refund amount must be greater than zero.");

        // Atomic: payment row lock + cumulative-refund recheck + refund insert.
        await using var tx = await _db.Database.BeginTransactionAsync();
        Refund refund;
        try
        {
            // Lock the payment row first so concurrent refunds of the same payment queue up.
            var locked = await _db.Database
                .SqlQuery<int>($"SELECT PaymentID AS Value FROM Payments WITH (UPDLOCK, ROWLOCK) WHERE PaymentID = {dto.PaymentID}")
                .ToListAsync();
            if (locked.Count == 0)
                return (null, "Payment not found.");

            // Read everything after the lock, never from a stale tracked copy.
            _db.ChangeTracker.Clear();
            var payment = await _db.Payments.FirstOrDefaultAsync(p => p.PaymentID == dto.PaymentID);
            if (payment == null)
                return (null, "Payment not found.");

            if (payment.PaymentStatus != PaymentStatus.Completed)
                return (null, "Only a completed payment can be refunded.");

            var alreadyRefunded = await _db.Refunds
                .Where(r => r.PaymentID == dto.PaymentID)
                .SumAsync(r => r.Amount);

            if (alreadyRefunded + dto.Amount > payment.Amount)
                return (null,
                    $"Refund exceeds remaining refundable amount " +
                    $"({payment.Amount - alreadyRefunded:C}).");

            var openShift = await GetOpenShiftAsync(staffID);
            if (openShift == null && IsCashier(role))
                return (null, ShiftRequiredMessage);

            refund = new Refund
            {
                PaymentID = dto.PaymentID,
                Amount = dto.Amount,
                Reason = dto.Reason,
                ApprovedByStaffID = staffID,
                ShiftID = openShift?.ShiftID,
                RefundDate = DateTime.UtcNow
            };

            _db.Refunds.Add(refund);

            if (alreadyRefunded + dto.Amount == payment.Amount)
                payment.PaymentStatus = PaymentStatus.Refunded;

            // Tier A, after the Clear() above. Anchored to the (known) payment: one save, no extra round trip.
            _audit.Record(new AuditEntry(AuditActions.RefundCreated, "Payment", payment.PaymentID,
                $"Refunded {AuditEntry.Money(dto.Amount)} of payment #{payment.PaymentID} " +
                $"(order #{payment.OrderID}): {dto.Reason}")
            {
                Details = AuditEntry.D(("amount", dto.Amount), ("reason", dto.Reason),
                    ("method", payment.PaymentMethod.ToString()), ("paymentAmount", payment.Amount),
                    ("fullyRefunded", payment.PaymentStatus == PaymentStatus.Refunded),
                    ("shiftId", refund.ShiftID)),
                CorrelationType = "Order", CorrelationId = payment.OrderID
            });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        var approver = await _db.Staff.FindAsync(staffID);
        return (new RefundDto
        {
            RefundID = refund.RefundID,
            PaymentID = refund.PaymentID,
            Amount = refund.Amount,
            Reason = refund.Reason,
            ApprovedByStaffName = approver!.Name,
            RefundDate = refund.RefundDate
        }, null);
    }

    // ---------------------------------------------------------------
    // HELPERS
    // ---------------------------------------------------------------

    private async Task<PaymentDto?> LoadPaymentDtoAsync(
        int paymentId, bool orderFullyPaid, decimal remainingAmount, decimal changeDue)
    {
        var payment = await _db.Payments
            .Include(p => p.ProcessedByStaff)
            .Include(p => p.CollectedByStaff)
            .Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.PaymentID == paymentId);

        if (payment == null) return null;

        return new PaymentDto
        {
            PaymentID = payment.PaymentID,
            OrderID = payment.OrderID,
            Amount = payment.Amount,
            TaxAmount = payment.TaxAmount,
            DiscountAmount = payment.DiscountAmount,
            InvoiceNumber = payment.Order.InvoiceNumber,
            ReservationFee = payment.ReservationFee,
            PaymentMethod = payment.PaymentMethod.ToString(),
            PaymentStatus = payment.PaymentStatus.ToString(),
            ProcessedByStaffName = payment.ProcessedByStaff.Name,
            CollectedByStaffName = payment.CollectedByStaff?.Name,
            PaymentDate = payment.PaymentDate,
            OrderFullyPaid = orderFullyPaid,
            RemainingAmount = remainingAmount,
            ChangeDue = changeDue
        };
    }
}