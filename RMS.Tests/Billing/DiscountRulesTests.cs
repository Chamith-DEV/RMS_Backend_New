using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Billing;

// Menu-item restrictions, minimum quantity, the available list and the re-checks, against the real
// apply, void and payment services.
public class DiscountRulesTests : IDisposable
{
    private const int DishA = 101, DishB = 102, DishC = 103;

    private SqliteTestDb _sqlite = NewDatabase();
    private readonly BusinessClock _clock = TestClock.Colombo();

    public void Dispose() => _sqlite.Dispose();

    // ---------------- helpers ----------------

    private static SqliteTestDb NewDatabase()
    {
        var sqlite = new SqliteTestDb();
        using var db = sqlite.Create();
        foreach (var (id, name) in new[] { (DishA, "Rice"), (DishB, "Kottu"), (DishC, "Juice") })
            db.MenuItems.Add(new MenuItem { MenuItemID = id, CategoryID = 1, Name = name, Price = 100m });
        db.SaveChanges();
        return sqlite;
    }

    private int Discount(decimal value, DiscountType type = DiscountType.Percentage, int? minQty = null,
        decimal? minOrder = null, bool active = true, DateOnly? from = null, DateOnly? to = null,
        DiscountCategory? category = null, params int[] only)
    {
        using var db = _sqlite.Create();
        var discount = new Discount
        {
            Name = $"D{db.Discounts.Count() + 1}",
            DiscountCategory = category ?? (minQty != null ? DiscountCategory.Quantity : DiscountCategory.Manual),
            DiscountType = type, Value = value, MinQuantity = minQty, MinOrderAmount = minOrder,
            IsActive = active, ValidFrom = from, ValidTo = to,
            ScopedMenuItems = only.Select(id => new DiscountMenuItem { MenuItemID = id }).ToList()
        };
        db.Discounts.Add(discount);
        db.SaveChanges();
        return discount.DiscountID;
    }

    private sealed record Lines(int Order, int A, int B);

    // Rice 1 x 1000, Kottu 2 x 500. Subtotal 2000, no tax.
    private Lines NewOrder(int qtyB = 2, decimal priceB = 500m)
    {
        using var db = _sqlite.Create();
        var order = Seed.Order().DineIn().Item(1000m).Item(priceB, qty: qtyB).Build(db);
        var items = order.OrderItems.ToList();
        items[0].MenuItemID = DishA;
        items[1].MenuItemID = DishB;
        order.TotalAmount = 1000m + priceB * qtyB;
        order.InvoiceNumber = $"T-{order.OrderID}";
        db.SaveChanges();
        return new Lines(order.OrderID, items[0].OrderItemID, items[1].OrderItemID);
    }

    // line null: the whole order.
    private async Task<(BillPreviewDto? bill, ErrorDto? error)> Apply(int orderId, int discountId, int? line = null)
    {
        using var db = _sqlite.Create();
        var service = PrintingKit.Payments(db);
        var dto = new ApplyDiscountDto { DiscountID = discountId };
        return line == null
            ? await service.ApplyDiscountAsync(orderId, dto, 1)
            : await service.ApplyItemDiscountAsync(line.Value, dto, 1);
    }

    private async Task<decimal> Applied(int orderId, int discountId, int? line = null)
    {
        var (bill, error) = await Apply(orderId, discountId, line);
        Assert.Null(error);
        return bill!.DiscountAmount;
    }

    private async Task<List<AvailableDiscountDto>> Available(int orderId, int? line = null)
    {
        using var db = _sqlite.Create();
        return await PrintingKit.Payments(db).GetAvailableDiscountsAsync(orderId, line);
    }

    private async Task<List<string>> Void(int orderId, int itemId, bool sendFirst = true)
    {
        if (sendFirst)
        {
            using var kitchen = _sqlite.Create();
            await PrintingKit.Orders(kitchen).SendToKitchenAsync(orderId, 3);
        }
        var removed = new List<string>();
        using var db = _sqlite.Create();
        Assert.Null((await PrintingKit.Orders(db)
            .VoidItemAsync(orderId, itemId, new VoidOrderItemDto { Reason = "x" }, 3, removed)).error);
        return removed;
    }

    private async Task<(PaymentDto? payment, string? error, string? code)> Pay(int orderId, decimal? part = null)
    {
        using var db = _sqlite.Create();
        var service = PrintingKit.Payments(db);
        return part == null
            ? await service.ProcessPaymentAsync(orderId,
                new ProcessPaymentDto { PaymentMethod = "Cash", AmountTendered = 100000m }, 1, "Admin")
            : await service.ProcessPartialPaymentAsync(orderId,
                new ProcessPartialPaymentDto { Amount = part.Value, PaymentMethod = "Card" }, 1, "Admin");
    }

    private void Change(Action<RMS.Infrastructure.Data.RMSDbContext> change)
    {
        using var db = _sqlite.Create();
        change(db);
        db.SaveChanges();
    }

    // ---------------- restriction ----------------

    [Fact]
    public async Task A_restricted_discount_is_refused_on_another_dish_and_accepted_on_its_own()
    {
        var kottuOnly = Discount(10m, only: DishB);
        var order = NewOrder();

        var (_, error) = await Apply(order.Order, kottuOnly, order.A);

        Assert.Equal(("DISCOUNT_NOT_APPLICABLE", "This item is not eligible for this discount."),
            (error!.Code, error.Message));
        Assert.Equal(100m, await Applied(order.Order, kottuOnly, order.B));   // 10% of 1000
    }

    [Fact]
    public async Task A_percentage_on_a_mixed_order_takes_the_eligible_dishes_only()
    {
        var kottuOnly = Discount(10m, only: DishB);
        var order = NewOrder();

        Assert.Equal(100m, await Applied(order.Order, kottuOnly));   // not 200
    }

    [Theory]
    [InlineData(300, 300)]     // below the eligible subtotal
    [InlineData(1000, 1000)]
    [InlineData(5000, 1000)]   // capped at it, although the whole order is 2000
    public async Task A_fixed_amount_on_a_mixed_order_is_capped_at_the_eligible_dishes(int value, int expected)
    {
        var kottuOnly = Discount(value, DiscountType.FixedAmount, only: DishB);
        var order = NewOrder();

        Assert.Equal(expected, await Applied(order.Order, kottuOnly));
    }

    [Fact]
    public async Task An_order_with_no_eligible_dish_is_refused()
    {
        var juiceOnly = Discount(10m, only: DishC);
        var order = NewOrder();

        var (_, error) = await Apply(order.Order, juiceOnly);

        Assert.Equal("DISCOUNT_NOT_APPLICABLE", error!.Code);
        Assert.Equal("No item on this order is eligible for this discount.", error.Message);
    }

    [Fact]
    public async Task The_eligible_base_is_after_item_discounts_and_two_discounts_never_exceed_the_dish()
    {
        var itemTen = Discount(10m);
        var kottuTen = Discount(10m, only: DishB);
        var kottuBig = Discount(5000m, DiscountType.FixedAmount, only: DishB);
        var order = NewOrder();

        await Applied(order.Order, itemTen, order.B);                    // 100 off the Kottu
        Assert.Equal(190m, await Applied(order.Order, kottuTen));        // + 10% of the 900 left
        Assert.Equal(1000m, await Applied(order.Order, kottuBig));       // only the other 810 remained
        using var db = _sqlite.Create();
        Assert.Equal(810m, db.OrderDiscounts.Single(d => d.DiscountID == kottuBig).AmountApplied);
    }

    [Fact]
    public async Task A_restricted_and_an_open_discount_share_the_bill_without_exceeding_it()
    {
        var kottuAll = Discount(100m, only: DishB);
        var openAll = Discount(100m);
        var order = NewOrder();

        Assert.Equal(1000m, await Applied(order.Order, kottuAll));
        Assert.Equal(2000m, await Applied(order.Order, openAll));   // the whole bill, not 3000
    }

    // ---------------- minimum quantity ----------------

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public async Task A_single_item_counts_that_lines_quantity(int quantity, bool accepted)
    {
        var buyThree = Discount(10m, minQty: 3);
        var order = NewOrder(qtyB: quantity);   // the order as a whole always has one unit more

        var (_, error) = await Apply(order.Order, buyThree, order.B);

        Assert.Equal(accepted ? null : "DISCOUNT_MIN_QUANTITY", error?.Code);
        if (!accepted) Assert.Equal("Needs a quantity of 3 on this item (has 2).", error!.Message);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public async Task A_whole_order_counts_the_eligible_units_only(int kottuUnits, bool accepted)
    {
        var buyThreeKottu = Discount(10m, minQty: 3, only: DishB);
        var order = NewOrder(qtyB: kottuUnits);   // the Rice never counts

        var (_, error) = await Apply(order.Order, buyThreeKottu);

        Assert.Equal(accepted ? null : "DISCOUNT_MIN_QUANTITY", error?.Code);
        if (!accepted) Assert.Equal("Needs 3 eligible items on the order (has 2).", error!.Message);
    }

    // ---------------- dates ----------------

    [Fact]
    public async Task Out_of_date_and_inactive_discounts_are_left_out_and_refused()
    {
        var today = _clock.CurrentBusinessDate();
        var expired = Discount(10m, to: today.AddDays(-1));          // a Manual one with an end date
        var later = Discount(10m, from: today.AddDays(1));
        var off = Discount(10m, active: false);
        var lastDay = Discount(10m, from: today, to: today);
        var order = NewOrder();

        Assert.Equal(new[] { lastDay }, (await Available(order.Order)).Select(d => d.DiscountID));
        Assert.Equal("DISCOUNT_EXPIRED", (await Apply(order.Order, expired)).error!.Code);
        Assert.Equal("DISCOUNT_NOT_STARTED", (await Apply(order.Order, later)).error!.Code);
        Assert.Equal("DISCOUNT_INACTIVE", (await Apply(order.Order, off)).error!.Code);
    }

    // ---------------- the list and the apply check ----------------

    [Fact]
    public async Task The_list_and_the_apply_check_never_disagree()
    {
        var today = _clock.CurrentBusinessDate();
        // Every kind of answer, made again on each fresh database.
        List<int> Definitions() => new()
        {
            Discount(10m),
            Discount(100m),                                              // takes everything
            Discount(10m, only: DishB),
            Discount(10m, only: DishC),
            Discount(10m, minQty: 2),
            Discount(10m, minQty: 3),
            Discount(10m, minQty: 4),
            Discount(10m, minQty: 3, only: DishB),
            Discount(10m, minOrder: 2000m),
            Discount(10m, minOrder: 2001m),
            Discount(1900m, DiscountType.FixedAmount),                   // too much once part paid
            Discount(10m, active: false),
            Discount(10m, to: today.AddDays(-1)),
            Discount(10m, from: today.AddDays(1)),
            Discount(10m, category: DiscountCategory.Seasonal)          // no dates set
        };

        var checks = 0;
        var seen = new HashSet<string>();
        var discountCount = Definitions().Count;

        foreach (var state in new[] { "fresh", "discounted", "part paid" })
        for (var target = 0; target < 3; target++)        // whole order, Rice line, Kottu line
        for (var index = 0; index < discountCount; index++)
        {
            _sqlite.Dispose();
            _sqlite = NewDatabase();
            var ids = Definitions();
            var order = NewOrder();
            var line = target == 0 ? (int?)null : target == 1 ? order.A : order.B;

            if (state == "discounted")
            {
                await Applied(order.Order, ids[0]);               // already on the order
                await Applied(order.Order, ids[2], order.B);      // already on the Kottu line
                await Applied(order.Order, ids[1], order.A);      // the Rice is fully discounted
            }
            if (state == "part paid")
                Assert.Null((await Pay(order.Order, part: 500m)).error);

            var listed = (await Available(order.Order, line)).SingleOrDefault(d => d.DiscountID == ids[index]);
            var (_, error) = await Apply(order.Order, ids[index], line);
            var where = $"{state}, target {target}, discount {index}: listed={listed?.Available} " +
                        $"{listed?.UnavailableCode}, apply={error?.Code}";

            if (listed == null) Assert.True(error != null, where);
            else Assert.True(listed.Available == (error == null) && listed.UnavailableCode == error?.Code, where);

            seen.Add(error?.Code ?? "OK");
            checks++;
        }

        Assert.Equal(3 * 3 * discountCount, checks);
        // The loop really reached each answer, so agreement means something.
        foreach (var code in new[]
                 {
                     "OK", "DISCOUNT_NOT_APPLICABLE", "DISCOUNT_MIN_QUANTITY", "DISCOUNT_MIN_ORDER",
                     "DISCOUNT_ALREADY_APPLIED", "DISCOUNT_NOTHING_LEFT", "DISCOUNT_EXCEEDS_PAID_AMOUNT",
                     "DISCOUNT_INACTIVE", "DISCOUNT_EXPIRED", "DISCOUNT_NOT_STARTED"
                 })
            Assert.Contains(code, seen);
    }

    // ---------------- removing lines ----------------

    [Theory]
    [InlineData(true)]    // voided after it was sent to the kitchen
    [InlineData(false)]   // removed before it was sent
    public async Task Removing_a_line_takes_off_what_no_longer_qualifies(bool sent)
    {
        var buyThree = Discount(10m, minQty: 3);
        var kottuOnly = Discount(10m, only: DishB);
        var bigOrder = Discount(10m, minOrder: 1500m);
        var plain = Discount(5m);
        var order = NewOrder();
        foreach (var id in new[] { buyThree, kottuOnly, bigOrder, plain })
            await Applied(order.Order, id);

        var removed = await Void(order.Order, order.B, sendFirst: sent);

        Assert.Equal(3, removed.Count);
        Assert.Contains("D1: Needs 3 eligible items on the order (has 1).", removed);
        Assert.Contains("D2: No item on this order is eligible for this discount.", removed);
        using var db = _sqlite.Create();
        var kept = db.OrderDiscounts.Single();
        Assert.Equal((plain, 50m), (kept.DiscountID, kept.AmountApplied));
        var audit = db.AuditLogs.Where(a => a.ActionType == AuditActions.DiscountRemoved).ToList();
        Assert.Equal(3, audit.Count);
        Assert.All(audit, a => Assert.Equal(1, a.StaffID));
        Assert.Contains(audit, a => a.Details!.Contains("\"during\":\"void\"") && a.Details.Contains("Needs 3"));
    }

    [Fact]
    public async Task Removing_a_line_does_not_re_check_dates_or_the_active_switch()
    {
        var today = _clock.CurrentBusinessDate();
        var seasonal = Discount(10m, category: DiscountCategory.Seasonal, from: today, to: today);
        var order = NewOrder();
        await Applied(order.Order, seasonal);
        Change(db =>
        {
            var d = db.Discounts.Single(x => x.DiscountID == seasonal);
            d.ValidFrom = d.ValidTo = today.AddDays(-1);
            d.IsActive = false;
        });

        Assert.Empty(await Void(order.Order, order.B));

        using var check = _sqlite.Create();
        Assert.Equal(100m, check.OrderDiscounts.Single().AmountApplied);
    }

    // ---------------- re-check at payment ----------------

    // The restriction is edited after the discount was applied: the open order no longer qualifies.
    private async Task<Lines> StaleOrder()
    {
        var discount = Discount(10m, only: DishB);
        var order = NewOrder();
        await Applied(order.Order, discount);
        Change(db =>
        {
            db.DiscountMenuItems.RemoveRange(db.DiscountMenuItems);
            db.DiscountMenuItems.Add(new DiscountMenuItem { DiscountID = discount, MenuItemID = DishC });
        });
        return order;
    }

    [Theory]
    [InlineData(null)]    // pay in full
    [InlineData(500)]     // part payment
    public async Task Payment_removes_the_discount_records_nothing_and_works_on_retry(int? part)
    {
        var order = await StaleOrder();

        var (payment, error, code) = await Pay(order.Order, part);

        Assert.Null(payment);
        Assert.Equal(DiscountRules.RemovedAtPaymentCode, code);
        Assert.Contains("No payment was taken.", error);
        Assert.Contains("D1: No item on this order is eligible", error);
        Assert.Contains("The new total is LKR 2000.00.", error);
        using (var db = _sqlite.Create())
        {
            Assert.Empty(db.Payments);
            Assert.Empty(db.OrderDiscounts);
            var row = db.AuditLogs.Single(a => a.ActionType == AuditActions.DiscountRemoved);
            Assert.Equal(1, row.StaffID);
            Assert.Contains("\"during\":\"payment\"", row.Details);
            Assert.Null(db.Orders.Single().PaidAt);
        }

        var retry = await Pay(order.Order, part);

        Assert.Null(retry.error);
        Assert.Equal(part ?? 2000m, retry.payment!.Amount);
    }

    [Fact]
    public async Task Payment_leaves_qualifying_discounts_alone()
    {
        var discount = Discount(10m, only: DishB);
        var order = NewOrder();
        await Applied(order.Order, discount);

        var (payment, error, _) = await Pay(order.Order);

        Assert.Null(error);
        Assert.Equal((1900m, 100m), (payment!.Amount, payment.DiscountAmount));
    }

    // ---------------- paid orders ----------------

    [Fact]
    public async Task A_paid_order_never_changes_whatever_happens_to_the_discount()
    {
        var discount = Discount(10m, only: DishB);
        var order = NewOrder();
        await Applied(order.Order, discount);
        var paymentId = (await Pay(order.Order)).payment!.PaymentID;

        async Task<string> Picture()
        {
            using var db = _sqlite.Create();
            var billing = new BillingCalculator(db);
            var receipt = (await new ReceiptService(db, billing, new SettingsService(db, PrintingKit.Audit(db)))
                .GetReceiptAsync(paymentId)).receipt!;
            var report = await new ReportService(db, _clock)
                .GetDiscountsGivenReportAsync(_clock.CurrentBusinessDate(), _clock.CurrentBusinessDate());
            var totals = (await billing.CalculateAsync(order.Order))!;
            return $"{receipt.DiscountAmount}|{receipt.GrandTotal}|{totals.GrandTotal}|" +
                   $"{db.OrderDiscounts.Single().AmountApplied}|{report.Sum(r => r.TotalAmountGiven)}";
        }

        var before = await Picture();
        Change(db =>
        {
            var d = db.Discounts.Single(x => x.DiscountID == discount);
            d.Value = 50m;
            d.MinOrderAmount = 99999m;
            db.DiscountMenuItems.RemoveRange(db.DiscountMenuItems);
        });
        using (var db = _sqlite.Create())
        {
            var billing = new BillingCalculator(db);
            Assert.Empty(await billing.RemoveIneligibleDiscountsAsync(order.Order));
            await billing.RecalculateDiscountsAsync(order.Order);
        }

        Assert.Equal(before, await Picture());
        Assert.Empty(await Available(order.Order));
    }

    // ---------------- definitions ----------------

    [Fact]
    public async Task A_discount_keeps_its_menu_items_and_empty_means_all()
    {
        using var db = _sqlite.Create();
        var service = new DiscountService(db, _clock, PrintingKit.Audit(db));
        var create = new CreateDiscountDto
        {
            Name = "Kottu deal", DiscountCategory = "Manual", DiscountType = "Percentage", Value = 10m,
            MenuItemIDs = new() { DishB, DishB, DishC }
        };
        UpdateDiscountDto Edit(List<int>? ids) => new()
        {
            Name = "Kottu deal", DiscountCategory = "Manual", DiscountType = "Percentage", Value = 10m,
            IsActive = true, MenuItemIDs = ids
        };

        var (created, _) = await service.CreateAsync(create);
        Assert.Equal(new[] { "Juice", "Kottu" }, created!.MenuItemNames);

        var unchanged = (await service.UpdateAsync(created.DiscountID, Edit(null))).discount!;
        Assert.Equal(2, unchanged.MenuItemIDs.Count);
        var narrowed = (await service.UpdateAsync(created.DiscountID, Edit(new() { DishA }))).discount!;
        Assert.Equal(new[] { DishA }, narrowed.MenuItemIDs);
        var (_, error) = await service.UpdateAsync(created.DiscountID, Edit(new() { 999 }));
        Assert.Equal("VALIDATION_ERROR", error!.Code);
        Assert.Empty((await service.UpdateAsync(created.DiscountID, Edit(new()))).discount!.MenuItemIDs);
    }

    [Fact]
    public async Task A_dish_a_discount_is_limited_to_cannot_be_deleted_but_can_be_hidden()
    {
        var discount = Discount(10m, only: DishC);
        using var db = _sqlite.Create();
        var menu = new MenuService(db, PrintingKit.Audit(db));

        var (deleted, error) = await menu.DeleteMenuItemAsync(DishC);

        Assert.False(deleted);
        Assert.Equal(MenuService.MenuItemInDiscountMessage, error);
        db.MenuItems.Single(m => m.MenuItemID == DishC).IsAvailable = false;
        db.SaveChanges();
        Assert.Equal(DishC, db.DiscountMenuItems.Single(d => d.DiscountID == discount).MenuItemID);
        Assert.True((await menu.DeleteMenuItemAsync(DishA)).success);
    }
}
