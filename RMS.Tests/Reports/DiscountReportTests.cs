using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Reports;

// The discount report against the real apply, pay, void and refund services.
public class DiscountReportTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 10);
    // 12:00 in Colombo on that day.
    private static readonly DateTime Noon = new(2026, 12, 10, 6, 30, 0, DateTimeKind.Utc);

    private readonly SqliteTestDb _sqlite = new();
    private readonly BusinessClock _clock = TestClock.Colombo();

    public void Dispose() => _sqlite.Dispose();

    // ---------------- helpers ----------------

    private async Task<int> NewDiscount(string name, decimal percent)
    {
        using var db = _sqlite.Create();
        var (discount, error) = await new DiscountService(db, _clock, PrintingKit.Audit(db)).CreateAsync(
            new CreateDiscountDto
            {
                Name = name, DiscountCategory = "Manual", DiscountType = "Percentage",
                Value = percent, IsActive = true
            });
        Assert.Null(error);
        return discount!.DiscountID;
    }

    private (int order, int item) NewOrder(decimal price = 1000m)
    {
        using var db = _sqlite.Create();
        var order = Seed.Order().DineIn().Item(price).Build(db);
        order.InvoiceNumber = $"T-{order.OrderID}";   // the test number service repeats one number
        db.SaveChanges();
        return (order.OrderID, order.OrderItems.First().OrderItemID);
    }

    private async Task OrderDiscount(int orderId, int discountId)
    {
        using var db = _sqlite.Create();
        Assert.Null((await PrintingKit.Payments(db)
            .ApplyDiscountAsync(orderId, new ApplyDiscountDto { DiscountID = discountId }, 1)).error);
    }

    private async Task ItemDiscount(int itemId, int discountId)
    {
        using var db = _sqlite.Create();
        Assert.Null((await PrintingKit.Payments(db)
            .ApplyItemDiscountAsync(itemId, new ApplyDiscountDto { DiscountID = discountId }, 1)).error);
    }

    private async Task<int> Pay(int orderId, DateTime? at = null)
    {
        int paymentId;
        using (var db = _sqlite.Create())
        {
            var (payment, error, _) = await PrintingKit.Payments(db).ProcessPaymentAsync(orderId,
                new ProcessPaymentDto { PaymentMethod = "Cash", AmountTendered = 100000m }, 1, "Admin");
            Assert.Null(error);
            paymentId = payment!.PaymentID;
        }
        Move(paymentId, at ?? Noon, closesOrder: true);
        return paymentId;
    }

    private async Task<int> PayPart(int orderId, decimal amount, DateTime at, bool closesOrder)
    {
        int paymentId;
        using (var db = _sqlite.Create())
        {
            var (payment, error, _) = await PrintingKit.Payments(db).ProcessPartialPaymentAsync(orderId,
                new ProcessPartialPaymentDto { Amount = amount, PaymentMethod = "Card" }, 1, "Admin");
            Assert.Null(error);
            paymentId = payment!.PaymentID;
        }
        Move(paymentId, at, closesOrder);
        return paymentId;
    }

    // The services stamp "now"; the tests need fixed days.
    private void Move(int paymentId, DateTime at, bool closesOrder)
    {
        using var db = _sqlite.Create();
        var payment = db.Payments.Single(p => p.PaymentID == paymentId);
        payment.PaymentDate = at;
        if (closesOrder) db.Orders.Single(o => o.OrderID == payment.OrderID).PaidAt = at;
        db.SaveChanges();
    }

    private async Task<List<DiscountsGivenReportDto>> Report(DateOnly? from = null, DateOnly? to = null)
    {
        using var db = _sqlite.Create();
        return await new ReportService(db, _clock).GetDiscountsGivenReportAsync(from ?? Day, to ?? from ?? Day);
    }

    private async Task<decimal> ReceiptDiscount(int paymentId)
    {
        using var db = _sqlite.Create();
        return (await new ReceiptService(db, new BillingCalculator(db),
            new SettingsService(db, PrintingKit.Audit(db))).GetReceiptAsync(paymentId)).receipt!.DiscountAmount;
    }

    private static (string, int, int, decimal) Line(DiscountsGivenReportDto r) =>
        (r.DiscountName, r.OrderUses, r.ItemUses, r.TotalAmountGiven);

    // ---------------- the table in the bug report ----------------

    [Fact]
    public async Task A_whole_order_discount_is_listed_by_name()
    {
        var ten = await NewDiscount("Staff meal", 10m);
        var (order, _) = NewOrder();
        await OrderDiscount(order, ten);
        var payment = await Pay(order);

        var row = Assert.Single(await Report());

        Assert.Equal(("Staff meal", 1, 0, 100m), Line(row));
        Assert.Equal((ten, "Manual", 1), (row.DiscountID, row.DiscountCategory, row.TimesUsed));
        Assert.Equal(100m, await ReceiptDiscount(payment));
    }

    [Fact]
    public async Task A_single_item_discount_is_listed()
    {
        var ten = await NewDiscount("Chef's choice", 10m);
        var (order, item) = NewOrder();
        await ItemDiscount(item, ten);
        var payment = await Pay(order);

        Assert.Equal(("Chef's choice", 0, 1, 100m), Line(Assert.Single(await Report())));
        Assert.Equal(100m, await ReceiptDiscount(payment));
    }

    [Fact]
    public async Task Both_together_add_up_to_the_receipt_without_counting_twice()
    {
        var ten = await NewDiscount("Item ten", 10m);
        var five = await NewDiscount("Bill five", 5m);
        var (order, item) = NewOrder();
        await ItemDiscount(item, ten);
        await OrderDiscount(order, five);   // 5% of the 900 left after the item discount
        var payment = await Pay(order);

        var rows = await Report();

        Assert.Equal(new[] { ("Item ten", 0, 1, 100m), ("Bill five", 1, 0, 45m) }, rows.Select(Line));
        Assert.Equal(rows.Sum(r => r.TotalAmountGiven), await ReceiptDiscount(payment));
    }

    [Fact]
    public async Task Open_and_cancelled_orders_are_not_counted()
    {
        var ten = await NewDiscount("Ten", 10m);
        var (open, openItem) = NewOrder();
        await OrderDiscount(open, ten);
        await ItemDiscount(openItem, ten);
        var (partPaid, _) = NewOrder();
        await OrderDiscount(partPaid, ten);
        await PayPart(partPaid, 100m, Noon, closesOrder: false);
        var (cancelled, _) = NewOrder();
        await OrderDiscount(cancelled, ten);
        using (var db = _sqlite.Create())
        {
            db.Orders.Single(o => o.OrderID == cancelled).CancelledAt = Noon;
            db.SaveChanges();
        }

        Assert.Empty(await Report(Day.AddDays(-1), Day.AddDays(1)));
    }

    [Fact]
    public async Task A_discount_applied_yesterday_counts_on_the_day_the_order_is_paid()
    {
        var ten = await NewDiscount("Ten", 10m);
        var (order, _) = NewOrder();
        await OrderDiscount(order, ten);
        using (var db = _sqlite.Create())
        {
            db.OrderDiscounts.Single().AppliedAt = Noon.AddDays(-1);
            db.SaveChanges();
        }
        await Pay(order);

        Assert.Empty(await Report(Day.AddDays(-1)));
        Assert.Equal(100m, Assert.Single(await Report()).TotalAmountGiven);
    }

    // ---------------- paid date ----------------

    [Fact]
    public async Task The_day_changes_at_Colombo_midnight()
    {
        var ten = await NewDiscount("Ten", 10m);
        var midnight = new DateTime(2026, 12, 9, 18, 30, 0, DateTimeKind.Utc);
        var (before, _) = NewOrder();
        await OrderDiscount(before, ten);
        await Pay(before, midnight.AddSeconds(-1));
        var (after, _) = NewOrder(2000m);
        await OrderDiscount(after, ten);
        await Pay(after, midnight);

        Assert.Equal(100m, Assert.Single(await Report(Day.AddDays(-1))).TotalAmountGiven);
        Assert.Equal(200m, Assert.Single(await Report()).TotalAmountGiven);
    }

    [Fact]
    public async Task A_split_payment_counts_once_on_the_day_of_the_final_payment()
    {
        var ten = await NewDiscount("Ten", 10m);
        var (order, _) = NewOrder();
        await OrderDiscount(order, ten);
        await PayPart(order, 400m, Noon.AddDays(-1), closesOrder: false);
        var final = await PayPart(order, 500m, Noon, closesOrder: true);

        Assert.Empty(await Report(Day.AddDays(-1)));
        Assert.Equal(("Ten", 1, 0, 100m), Line(Assert.Single(await Report())));
        Assert.Equal(("Ten", 1, 0, 100m), Line(Assert.Single(await Report(Day.AddDays(-1), Day))));
        Assert.Equal(100m, await ReceiptDiscount(final));
    }

    // ---------------- voids, refunds, changed definitions ----------------

    [Fact]
    public async Task A_voided_items_discount_is_not_counted()
    {
        var ten = await NewDiscount("Ten", 10m);
        int order, voided;
        using (var db = _sqlite.Create())
        {
            var o = Seed.Order().DineIn().Item(1000m).Item(500m).Build(db);
            order = o.OrderID;
            voided = o.OrderItems.Single(i => i.UnitPrice == 500m).OrderItemID;
        }
        await ItemDiscount(voided, ten);
        using (var db = _sqlite.Create())
            Assert.Null((await PrintingKit.Orders(db).SendToKitchenAsync(order, 3)).error);
        using (var db = _sqlite.Create())
            Assert.Null((await PrintingKit.Orders(db)
                .VoidItemAsync(order, voided, new VoidOrderItemDto { Reason = "x" }, 3)).error);
        var payment = await Pay(order);

        Assert.Empty(await Report());
        Assert.Equal(0m, await ReceiptDiscount(payment));
    }

    [Fact]
    public async Task A_refunded_order_is_kept()
    {
        var ten = await NewDiscount("Ten", 10m);
        var (order, _) = NewOrder();
        await OrderDiscount(order, ten);
        var payment = await Pay(order);
        using (var db = _sqlite.Create())
        {
            var (_, error) = await PrintingKit.Payments(db).CreateRefundAsync(
                new CreateRefundDto { PaymentID = payment, Amount = 900m, Reason = "x" }, 1, "Admin");
            Assert.Null(error);
        }

        using (var db = _sqlite.Create())
            Assert.Equal(PaymentStatus.Refunded, db.Payments.Single().PaymentStatus);
        Assert.Equal(100m, Assert.Single(await Report()).TotalAmountGiven);
    }

    [Fact]
    public async Task A_renamed_switched_off_or_removed_discount_still_shows()
    {
        var ten = await NewDiscount("Old name", 10m);
        var (order, item) = NewOrder();
        await ItemDiscount(item, ten);
        await Pay(order);

        using (var db = _sqlite.Create())
        {
            // A used discount cannot be deleted through the app; it can be renamed and switched off.
            var (deleted, error) = await new DiscountService(db, _clock, PrintingKit.Audit(db)).DeleteAsync(ten);
            Assert.False(deleted);
            Assert.Equal("DISCOUNT_IN_USE", error!.Code);
            var discount = db.Discounts.Single(d => d.DiscountID == ten);
            discount.Name = "New name";
            discount.IsActive = false;
            db.SaveChanges();
        }
        Assert.Equal(("New name", 0, 1, 100m), Line(Assert.Single(await Report())));

        // Even if the definition were removed straight from the database, the money still shows.
        using (var db = _sqlite.Create())
        {
            db.Discounts.Remove(db.Discounts.Single(d => d.DiscountID == ten));
            db.SaveChanges();
        }
        Assert.Equal(($"Deleted discount #{ten}", 0, 1, 100m), Line(Assert.Single(await Report())));
    }

    // ---------------- the report follows what was charged ----------------

    [Theory]
    [InlineData(100.01, 100.00)]   // rows a cent over the charge
    [InlineData(99.99, 100.00)]    // and a cent under
    public async Task The_charged_total_wins_over_the_rows_and_nothing_stored_changes(
        double rowAmount, double charged)
    {
        var ten = await NewDiscount("Ten", 10m);
        var (order, _) = NewOrder();
        await OrderDiscount(order, ten);
        var payment = await Pay(order);
        using (var db = _sqlite.Create())
        {
            db.OrderDiscounts.Single().AmountApplied = (decimal)rowAmount;
            db.SaveChanges();
        }

        Assert.Equal((decimal)charged, Assert.Single(await Report()).TotalAmountGiven);
        Assert.Equal((decimal)charged, await ReceiptDiscount(payment));
        using var check = _sqlite.Create();
        Assert.Equal((decimal)rowAmount, check.OrderDiscounts.Single().AmountApplied);
    }

    [Fact]
    public async Task A_charge_with_no_record_and_an_old_order_without_totals_still_add_up()
    {
        var ten = await NewDiscount("Ten", 10m);
        var (unrecorded, _) = NewOrder();
        await OrderDiscount(unrecorded, ten);
        await Pay(unrecorded);
        var (old, _) = NewOrder(2000m);
        await OrderDiscount(old, ten);
        var oldPayment = await Pay(old, Noon.AddDays(1));
        using (var db = _sqlite.Create())
        {
            db.OrderDiscounts.Remove(db.OrderDiscounts.Single(d => d.OrderID == unrecorded));
            var order = db.Orders.Single(o => o.OrderID == old);
            order.Subtotal = order.ItemDiscountTotal = order.OrderDiscountTotal = null;
            db.SaveChanges();
        }

        Assert.Equal(("Not recorded", 1, 0, 100m), Line(Assert.Single(await Report())));
        Assert.Equal(("Ten", 1, 0, 200m), Line(Assert.Single(await Report(Day.AddDays(1)))));
        Assert.Equal(200m, await ReceiptDiscount(oldPayment));
    }

    // ---------------- agrees with Sales Summary ----------------

    [Fact]
    public async Task The_report_total_equals_Total_discount_on_Sales_Summary()
    {
        var ten = await NewDiscount("Ten", 10m);
        var five = await NewDiscount("Five", 5m);

        var (both, bothItem) = NewOrder(1234.55m);
        await ItemDiscount(bothItem, ten);
        await OrderDiscount(both, five);
        await Pay(both);

        var (split, _) = NewOrder();
        await OrderDiscount(split, ten);
        await PayPart(split, 400m, Noon.AddDays(-1), closesOrder: false);
        await PayPart(split, 500m, Noon, closesOrder: true);

        var (refunded, refundedItem) = NewOrder(750m);
        await ItemDiscount(refundedItem, five);
        var payment = await Pay(refunded, Noon.AddDays(-1));
        using (var db = _sqlite.Create())
            Assert.Null((await PrintingKit.Payments(db).CreateRefundAsync(
                new CreateRefundDto { PaymentID = payment, Amount = 100m, Reason = "x" }, 1, "Admin")).error);

        var (open, _) = NewOrder();
        await OrderDiscount(open, ten);
        var (plain, _) = NewOrder();
        await Pay(plain);

        foreach (var day in new[] { Day.AddDays(-1), Day })
        {
            using var db = _sqlite.Create();
            var summary = await new ReportService(db, _clock).GetSalesSummaryAsync(day);
            var total = (await Report(day)).Sum(r => r.TotalAmountGiven);

            Assert.True(total > 0);
            Assert.Equal(summary.TotalDiscount, total);
        }

        using var week = _sqlite.Create();
        var service = new ReportService(week, _clock);
        // Monday 7 to Sunday 13 December: the week holding both days.
        var weekly = await service.GetWeeklySalesByDateAsync(Day, DayOfWeek.Monday);
        var withTotals = await service.GetDiscountsGivenWithTotalsAsync(new(2026, 12, 7), new(2026, 12, 13));
        Assert.Equal(weekly.TotalDiscount, withTotals.Totals.TotalAmountGiven);
    }
}
