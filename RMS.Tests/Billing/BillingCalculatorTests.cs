using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Billing;

public class BillingCalculatorTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 18, 9, 0, 0, DateTimeKind.Utc);
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    // Seeds with one context and calculates with a fresh one, like two separate requests.
    private async Task<RMS.Application.DTOs.OrderBillTotals> CalculateAsync(OrderBuilder builder)
    {
        int id;
        using (var seedDb = _sqlite.Create()) id = builder.Build(seedDb).OrderID;
        using var db = _sqlite.Create();
        var totals = await new BillingCalculator(db).CalculateAsync(id);
        Assert.NotNull(totals);
        return totals!;
    }

    // ---- subtotal -------------------------------------------------------------------------

    [Fact]
    public async Task CalculateAsync_MultipleItems_SubtotalIsSumOfPriceTimesQuantity()
    {
        var t = await CalculateAsync(Seed.Order().Item(12.50m, 2).Item(8m, 3).Item(0.99m));

        Assert.Equal(25m + 24m + 0.99m, t.Subtotal);
        Assert.Equal(49.99m, t.GrandTotal);
    }

    [Fact]
    public async Task CalculateAsync_ModifiersAndVoidedItem_ModifiersCountPerPortionAndVoidedItemIsIgnored()
    {
        // (10 + 2 x 2) x 3 = 42; the voided 100 item must not count.
        var t = await CalculateAsync(Seed.Order()
            .Item(10m, qty: 3, modifierExtra: 2m, modifierQty: 2)
            .Item(100m, voided: true));

        Assert.Equal(42m, t.Subtotal);
    }

    [Fact]
    public async Task CalculateAsync_EmptyOrder_AllFiguresAreZero()
    {
        var t = await CalculateAsync(Seed.Order().WithTax("VAT", 10m));

        Assert.Equal(0m, t.Subtotal);
        Assert.Equal(0m, t.TaxAmount);
        Assert.Equal(0m, t.GrandTotal);
        Assert.Equal(0m, t.Remaining);
    }

    // ---- discounts ------------------------------------------------------------------------

    [Fact]
    public async Task CalculateAsync_ItemDiscount_ReducesTheTaxableAmount()
    {
        var t = await CalculateAsync(Seed.Order()
            .Item(100m).ItemDiscount(DiscountType.FixedAmount, 10m, applied: 10m)
            .Item(50m));

        Assert.Equal(150m, t.Subtotal);
        Assert.Equal(10m, t.ItemDiscountTotal);
        Assert.Equal(140m, t.TaxableAmount);
    }

    [Fact]
    public async Task CalculateAsync_ItemDiscountLargerThanTheLine_IsCappedAtTheLineTotal()
    {
        var t = await CalculateAsync(Seed.Order()
            .Item(40m, qty: 2).ItemDiscount(DiscountType.FixedAmount, 500m, applied: 500m));

        Assert.Equal(80m, t.ItemDiscountTotal);
        Assert.Equal(0m, t.TaxableAmount);
        Assert.Equal(0m, t.GrandTotal);
    }

    [Fact]
    public async Task CalculateAsync_OrderDiscount_IsTakenAfterItemDiscountsAndCappedAtTheRemainingBase()
    {
        // base = 100 - 20 = 80; an order discount of 500 can only take 80.
        var t = await CalculateAsync(Seed.Order()
            .Item(100m).ItemDiscount(DiscountType.FixedAmount, 20m, applied: 20m)
            .OrderDiscount(DiscountType.FixedAmount, 500m, applied: 500m));

        Assert.Equal(20m, t.ItemDiscountTotal);
        Assert.Equal(80m, t.OrderDiscountTotal);
        Assert.Equal(0m, t.TaxableAmount);
    }

    // ---- tax ------------------------------------------------------------------------------

    [Fact]
    public async Task CalculateAsync_TaxRate_IsAppliedToTheDiscountedAmountNotTheSubtotal()
    {
        // 200 - 20 = 180 taxable; 10 % of 180 = 18.00 (not 20.00).
        var t = await CalculateAsync(Seed.Order().WithTax("VAT", 10m)
            .Item(200m).OrderDiscount(DiscountType.FixedAmount, 20m, applied: 20m));

        Assert.Equal(180m, t.TaxableAmount);
        Assert.Equal(18.00m, t.TaxAmount);
        Assert.Equal(198.00m, t.GrandTotal);
    }

    [Fact]
    public async Task CalculateAsync_TaxWithMoreThanTwoDecimals_IsRoundedToTwoDecimals()
    {
        // 33.33 x 7.5 % = 2.49975 -> 2.50
        var t = await CalculateAsync(Seed.Order().WithTax("Service", 7.5m).Item(33.33m));

        Assert.Equal(2.50m, t.TaxAmount);
        Assert.Equal(35.83m, t.GrandTotal);
    }

    // ---- reservation fee ------------------------------------------------------------------

    [Fact]
    public async Task CalculateAsync_ReservationFee_IsAddedAfterTaxAndIsNotTaxed()
    {
        int reservationId;
        using (var db = _sqlite.Create()) reservationId = Seed.Reservation(db, fee: 25m).ReservationID;

        var t = await CalculateAsync(Seed.Order().WithTax("VAT", 10m).Item(100m).ForReservation(reservationId));

        Assert.Equal(25m, t.ReservationFee);
        Assert.Equal(10m, t.TaxAmount);          // tax on 100, not on 125
        Assert.Equal(135m, t.GrandTotal);
    }

    // ---- paid so far / remaining ----------------------------------------------------------

    [Fact]
    public async Task CalculateAsync_PartialPayments_PaidSoFarIsTheirSumAndRemainingIsTheRest()
    {
        var t = await CalculateAsync(Seed.Order().WithTax("VAT", 10m).Item(100m)
            .Payment(40m, Now, PaymentMethod.Cash)
            .Payment(30m, Now, PaymentMethod.Card));

        Assert.Equal(110m, t.GrandTotal);
        Assert.Equal(70m, t.PaidSoFar);
        Assert.Equal(40m, t.Remaining);
    }

    [Fact]
    public async Task CalculateAsync_PaymentsExceedingTheTotal_RemainingIsZeroNeverNegative()
    {
        var t = await CalculateAsync(Seed.Order().Item(100m)
            .Payment(100m, Now).Payment(20m, Now));

        Assert.Equal(120m, t.PaidSoFar);
        Assert.Equal(0m, t.Remaining);
    }

    // ---- recomputing stored discount amounts ----------------------------------------------

    [Fact]
    public async Task RecalculateDiscountsAsync_PercentageOrderDiscount_IsTakenFromThePostItemDiscountBase()
    {
        int id;
        using (var seed = _sqlite.Create())
            id = Seed.Order().Item(200m).ItemDiscount(DiscountType.Percentage, 10m)   // 20.00
                .OrderDiscount(DiscountType.Percentage, 10m)                          // 10 % of 180 = 18.00
                .Build(seed).OrderID;

        using (var db = _sqlite.Create()) await new BillingCalculator(db).RecalculateDiscountsAsync(id);

        using var check = _sqlite.Create();
        var t = await new BillingCalculator(check).CalculateAsync(id);
        Assert.Equal(20.00m, t!.ItemDiscountTotal);
        Assert.Equal(18.00m, t.OrderDiscountTotal);
        Assert.Equal(162.00m, t.TaxableAmount);
    }

    [Fact]
    public async Task RecalculateDiscountsAsync_OrderDiscountsExceedingTheBase_AreScaledDownToExactlyTheBase()
    {
        int id;
        using (var seed = _sqlite.Create())
            id = Seed.Order().Item(100m)
                .OrderDiscount(DiscountType.FixedAmount, 70m)
                .OrderDiscount(DiscountType.FixedAmount, 50m)
                .Build(seed).OrderID;

        using (var db = _sqlite.Create()) await new BillingCalculator(db).RecalculateDiscountsAsync(id);

        using var check = _sqlite.Create();
        var amounts = check.OrderDiscounts.Where(od => od.OrderID == id).ToList().Select(od => od.AmountApplied).ToList();
        Assert.Equal(100m, amounts.Sum());
        Assert.All(amounts, a => Assert.InRange(a, 41m, 59m));
    }
}
