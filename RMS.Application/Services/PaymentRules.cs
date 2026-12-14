using System.Globalization;
using RMS.Application.DTOs;
using RMS.Domain.DEntities;

namespace RMS.Application.Services;

public enum PaymentMode
{
    // POST /pay: charges the whole remaining balance. A client amount is optional and only checked.
    Full,
    // POST /pay-partial: charges the amount the client sends.
    Partial
}

// Outcome of PaymentRules.Evaluate. When Accepted is false, Message explains why; Code is set for
// the new payment-amount errors and null for the older errors, which keep their existing responses.
public sealed record PaymentDecision(
    bool Accepted,
    decimal AmountApplied,
    decimal ChangeDue,
    bool ClosesOrder,
    decimal RemainingAfter,
    string? Code,
    string? Message)
{
    public static PaymentDecision Reject(string? code, string message) =>
        new(false, 0m, 0m, false, 0m, code, message);
}

// The payment amount rules in one pure place (no database, no clock). PaymentService calls the
// shape checks before its transaction and Evaluate inside it, after the order lock and the fresh
// bill calculation, so the totals passed in are the ones the payment is charged against.
public static class PaymentRules
{
    public const string AmountTooLow = "PAYMENT_AMOUNT_TOO_LOW";
    public const string AmountInvalid = "PAYMENT_AMOUNT_INVALID";
    public const string ExceedsRemaining = "PAYMENT_EXCEEDS_REMAINING";

    // Existing messages, kept word for word.
    public const string AlreadyPaidMessage = "This order has already been fully paid.";
    public const string NoBillableItemsMessage = "There are no billable items on this order.";

    // Same money format as the audit trail and the shift messages: invariant, 2 decimals.
    private static string M(decimal amount) =>
        amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static bool IsPositiveMoney(decimal value) =>
        value > 0m && decimal.Round(value, 2) == value;

    // Amount sent by the client: positive with at most 2 decimals (never silently rounded).
    public static PaymentDecision? CheckAmountShape(decimal? amount, bool required)
    {
        if (amount == null)
            return required
                ? PaymentDecision.Reject(AmountInvalid, "Payment amount is required.")
                : null;

        return IsPositiveMoney(amount.Value)
            ? null
            : PaymentDecision.Reject(AmountInvalid,
                "Payment amount must be greater than zero and have at most 2 decimal places.");
    }

    // Cash received: required for Cash, positive, at most 2 decimals. Ignored for Card and QR.
    public static PaymentDecision? CheckTenderedShape(PaymentMethod method, decimal? tendered)
    {
        if (method != PaymentMethod.Cash) return null;

        if (tendered == null)
            return PaymentDecision.Reject(AmountInvalid,
                "Cash received is required for cash payments.");

        return IsPositiveMoney(tendered.Value)
            ? null
            : PaymentDecision.Reject(AmountInvalid,
                "Cash received must be greater than zero and have at most 2 decimal places.");
    }

    public static PaymentDecision Evaluate(
        PaymentMethod method,
        PaymentMode mode,
        decimal? requestedAmount,
        decimal? amountTendered,
        OrderBillTotals totals)
    {
        // Existing rejections, unchanged text and no code.
        if (totals.GrandTotal <= 0m)
            return PaymentDecision.Reject(null, NoBillableItemsMessage);
        if (totals.Remaining <= 0m)
            return PaymentDecision.Reject(null, AlreadyPaidMessage);

        var shape = CheckAmountShape(requestedAmount, required: mode == PaymentMode.Partial)
                    ?? CheckTenderedShape(method, amountTendered);
        if (shape != null) return shape;

        var remaining = totals.Remaining;
        decimal applied;

        if (mode == PaymentMode.Full)
        {
            applied = remaining;

            if (requestedAmount.HasValue)
            {
                if (requestedAmount.Value < remaining)
                    return PaymentDecision.Reject(AmountTooLow,
                        $"Payment amount {M(requestedAmount.Value)} is less than the amount due " +
                        $"{M(remaining)}. Short by {M(remaining - requestedAmount.Value)}.");

                if (requestedAmount.Value > remaining)
                    return PaymentDecision.Reject(ExceedsRemaining,
                        $"Payment amount {M(requestedAmount.Value)} exceeds the remaining balance " +
                        $"of {M(remaining)}.");
            }
        }
        else
        {
            applied = requestedAmount!.Value;

            if (applied > remaining)
                return PaymentDecision.Reject(ExceedsRemaining,
                    $"Payment amount {M(applied)} exceeds the remaining balance of {M(remaining)}.");
        }

        var change = 0m;
        if (method == PaymentMethod.Cash)
        {
            var tendered = amountTendered!.Value;
            if (tendered < applied)
                return PaymentDecision.Reject(AmountTooLow,
                    $"Cash received {M(tendered)} is less than the " +
                    $"{(mode == PaymentMode.Full ? "amount due" : "payment amount")} " +
                    $"{M(applied)}. Short by {M(applied - tendered)}.");

            change = tendered - applied;
        }

        // Unchanged rule: the order is Paid only when the sum of its payments covers the total.
        var closes = totals.PaidSoFar + applied >= totals.GrandTotal;
        var remainingAfter = closes ? 0m : remaining - applied;

        return new PaymentDecision(true, applied, change, closes, remainingAfter, null, null);
    }
}
