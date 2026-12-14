using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;

namespace RMS.Tests.Payments;

// Pure rule tests: no database, no lock, no clock. Locking, the transaction and the invoice
// counter are NOT covered here (SQL Server specific): see the manual smoke steps.
public class PaymentRulesTests
{
    private static OrderBillTotals Bill(decimal grand, decimal paid = 0m) => new()
    {
        OrderID = 1,
        GrandTotal = grand,
        PaidSoFar = paid,
        Remaining = Math.Max(0m, grand - paid)
    };

    private static PaymentDecision Full(PaymentMethod m, OrderBillTotals b,
        decimal? amount = null, decimal? tendered = null) =>
        PaymentRules.Evaluate(m, PaymentMode.Full, amount, tendered, b);

    private static PaymentDecision Partial(PaymentMethod m, OrderBillTotals b,
        decimal amount, decimal? tendered = null) =>
        PaymentRules.Evaluate(m, PaymentMode.Partial, amount, tendered, b);

    // ---- lower amount ----

    [Fact]
    public void Full_pay_with_amount_lower_than_remaining_is_rejected_with_shortfall()
    {
        var d = Full(PaymentMethod.Card, Bill(1000m), amount: 800m);

        Assert.False(d.Accepted);
        Assert.Equal("PAYMENT_AMOUNT_TOO_LOW", d.Code);
        Assert.Contains("800.00", d.Message);
        Assert.Contains("1000.00", d.Message);
        Assert.Contains("Short by 200.00", d.Message);
    }

    [Fact]
    public void Cash_received_lower_than_amount_due_is_rejected()
    {
        var d = Full(PaymentMethod.Cash, Bill(1000m), tendered: 800m);

        Assert.False(d.Accepted);
        Assert.Equal("PAYMENT_AMOUNT_TOO_LOW", d.Code);
        Assert.Equal(
            "Cash received 800.00 is less than the amount due 1000.00. Short by 200.00.", d.Message);
    }

    [Fact]
    public void Partial_cash_received_lower_than_the_payment_amount_is_rejected()
    {
        var d = Partial(PaymentMethod.Cash, Bill(1000m), 400m, tendered: 300m);

        Assert.False(d.Accepted);
        Assert.Equal("PAYMENT_AMOUNT_TOO_LOW", d.Code);
        Assert.Contains("Short by 100.00", d.Message);
    }

    // ---- exact amount ----

    [Theory]
    [InlineData(PaymentMethod.Cash)]
    [InlineData(PaymentMethod.Card)]
    [InlineData(PaymentMethod.QR)]
    public void Exact_amount_passes_and_closes_the_order(PaymentMethod method)
    {
        var d = Full(method, Bill(1000m), amount: 1000m, tendered: 1000m);

        Assert.True(d.Accepted);
        Assert.Equal(1000m, d.AmountApplied);
        Assert.Equal(0m, d.ChangeDue);
        Assert.True(d.ClosesOrder);
        Assert.Equal(0m, d.RemainingAfter);
    }

    [Fact]
    public void Full_pay_without_amount_charges_the_remaining_balance()
    {
        var d = Full(PaymentMethod.Card, Bill(1000m, paid: 400m));

        Assert.True(d.Accepted);
        Assert.Equal(600m, d.AmountApplied);
        Assert.True(d.ClosesOrder);
    }

    // ---- overpayment ----

    [Fact]
    public void Cash_overpayment_gives_the_right_change_and_applies_only_the_amount_due()
    {
        var d = Full(PaymentMethod.Cash, Bill(1000m), tendered: 1500m);

        Assert.True(d.Accepted);
        Assert.Equal(1000m, d.AmountApplied);
        Assert.Equal(500m, d.ChangeDue);
    }

    [Fact]
    public void Partial_cash_change_is_tendered_minus_applied()
    {
        var d = Partial(PaymentMethod.Cash, Bill(1000m), 250m, tendered: 300m);

        Assert.True(d.Accepted);
        Assert.Equal(250m, d.AmountApplied);
        Assert.Equal(50m, d.ChangeDue);
        Assert.False(d.ClosesOrder);
        Assert.Equal(750m, d.RemainingAfter);
    }

    [Theory]
    [InlineData(PaymentMethod.Card)]
    [InlineData(PaymentMethod.QR)]
    public void Card_and_QR_overpayment_is_rejected(PaymentMethod method)
    {
        var partial = Partial(method, Bill(1000m), 1200m);
        var full = Full(method, Bill(1000m), amount: 1200m);

        Assert.Equal("PAYMENT_EXCEEDS_REMAINING", partial.Code);
        Assert.Equal("PAYMENT_EXCEEDS_REMAINING", full.Code);
        Assert.False(partial.Accepted);
        Assert.False(full.Accepted);
    }

    [Fact]
    public void Partial_cash_amount_above_remaining_is_rejected_even_with_enough_cash()
    {
        var d = Partial(PaymentMethod.Cash, Bill(1000m), 1200m, tendered: 2000m);

        Assert.Equal("PAYMENT_EXCEEDS_REMAINING", d.Code);
    }

    [Theory]
    [InlineData(PaymentMethod.Card)]
    [InlineData(PaymentMethod.QR)]
    public void Tendered_is_ignored_for_card_and_qr(PaymentMethod method)
    {
        // Even a value that would be invalid for Cash is ignored.
        var d = Partial(method, Bill(1000m), 500m, tendered: -5m);

        Assert.True(d.Accepted);
        Assert.Equal(0m, d.ChangeDue);
    }

    // ---- invalid amounts ----

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.01)]
    public void Zero_and_negative_partial_amounts_are_rejected(double value)
    {
        var d = Partial(PaymentMethod.Card, Bill(1000m), (decimal)value);

        Assert.False(d.Accepted);
        Assert.Equal("PAYMENT_AMOUNT_INVALID", d.Code);
    }

    [Fact]
    public void Three_decimal_amount_is_rejected_not_rounded()
    {
        var d = Partial(PaymentMethod.Card, Bill(1000m), 10.005m);

        Assert.False(d.Accepted);
        Assert.Equal("PAYMENT_AMOUNT_INVALID", d.Code);
    }

    [Fact]
    public void Trailing_zero_scale_is_not_a_third_decimal()
    {
        var d = Partial(PaymentMethod.Card, Bill(1000m), 10.500m);

        Assert.True(d.Accepted);
        Assert.Equal(10.5m, d.AmountApplied);
    }

    [Fact]
    public void Optional_full_pay_amount_must_also_be_valid_when_sent()
    {
        Assert.Equal("PAYMENT_AMOUNT_INVALID", Full(PaymentMethod.Card, Bill(1000m), amount: 0m).Code);
        Assert.Equal("PAYMENT_AMOUNT_INVALID", Full(PaymentMethod.Card, Bill(1000m), amount: -5m).Code);
        Assert.Equal("PAYMENT_AMOUNT_INVALID", Full(PaymentMethod.Card, Bill(1000m), amount: 1000.001m).Code);
    }

    [Fact]
    public void Cash_without_tendered_is_rejected_on_both_modes()
    {
        var full = Full(PaymentMethod.Cash, Bill(1000m));
        var partial = Partial(PaymentMethod.Cash, Bill(1000m), 100m);

        Assert.Equal("PAYMENT_AMOUNT_INVALID", full.Code);
        Assert.Equal("PAYMENT_AMOUNT_INVALID", partial.Code);
        Assert.Contains("Cash received is required", full.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Cash_tendered_must_be_positive(double tendered)
    {
        var d = Full(PaymentMethod.Cash, Bill(1000m), tendered: (decimal)tendered);

        Assert.Equal("PAYMENT_AMOUNT_INVALID", d.Code);
    }

    [Fact]
    public void Cash_tendered_with_three_decimals_is_rejected()
    {
        var d = Full(PaymentMethod.Cash, Bill(1000m), tendered: 1000.005m);

        Assert.Equal("PAYMENT_AMOUNT_INVALID", d.Code);
    }

    [Fact]
    public void Shape_checks_work_on_their_own_before_the_transaction()
    {
        Assert.Null(PaymentRules.CheckAmountShape(10m, required: true));
        Assert.Null(PaymentRules.CheckAmountShape(null, required: false));
        Assert.NotNull(PaymentRules.CheckAmountShape(null, required: true));
        Assert.NotNull(PaymentRules.CheckAmountShape(1.234m, required: false));
        Assert.Null(PaymentRules.CheckTenderedShape(PaymentMethod.Card, null));
        Assert.NotNull(PaymentRules.CheckTenderedShape(PaymentMethod.Cash, null));
    }

    // ---- split payments: the order closes only when the SUM covers the total ----

    [Fact]
    public void Split_payments_that_add_up_close_the_order_only_on_the_last_one()
    {
        // 1000 due: 400 cash, then 300 card, then the 300 left.
        var first = Partial(PaymentMethod.Cash, Bill(1000m), 400m, tendered: 400m);
        Assert.True(first.Accepted);
        Assert.False(first.ClosesOrder);
        Assert.Equal(600m, first.RemainingAfter);

        var second = Partial(PaymentMethod.Card, Bill(1000m, paid: 400m), 300m);
        Assert.True(second.Accepted);
        Assert.False(second.ClosesOrder);
        Assert.Equal(300m, second.RemainingAfter);

        var third = Partial(PaymentMethod.Card, Bill(1000m, paid: 700m), 300m);
        Assert.True(third.Accepted);
        Assert.True(third.ClosesOrder);
        Assert.Equal(0m, third.RemainingAfter);
    }

    [Fact]
    public void Split_payments_that_do_not_add_up_leave_the_order_open()
    {
        var d = Partial(PaymentMethod.Card, Bill(1000m, paid: 400m), 500m);

        Assert.True(d.Accepted);
        Assert.False(d.ClosesOrder);
        Assert.Equal(100m, d.RemainingAfter);
    }

    [Fact]
    public void Split_payment_that_would_overshoot_the_total_is_rejected()
    {
        var d = Partial(PaymentMethod.Card, Bill(1000m, paid: 700m), 400m);

        Assert.Equal("PAYMENT_EXCEEDS_REMAINING", d.Code);
        Assert.Contains("300.00", d.Message);
    }

    // ---- already paid / nothing to bill: existing responses, no code ----

    [Fact]
    public void Payment_after_the_order_is_fully_paid_is_rejected_with_the_existing_message()
    {
        var paid = Bill(1000m, paid: 1000m);

        var full = Full(PaymentMethod.Card, paid);
        var partial = Partial(PaymentMethod.Card, paid, 10m);

        foreach (var d in new[] { full, partial })
        {
            Assert.False(d.Accepted);
            Assert.Null(d.Code);
            Assert.Equal("This order has already been fully paid.", d.Message);
        }
    }

    [Fact]
    public void Order_with_nothing_billable_is_rejected_with_the_existing_message()
    {
        var d = Full(PaymentMethod.Card, Bill(0m));

        Assert.False(d.Accepted);
        Assert.Null(d.Code);
        Assert.Equal("There are no billable items on this order.", d.Message);
    }
}
