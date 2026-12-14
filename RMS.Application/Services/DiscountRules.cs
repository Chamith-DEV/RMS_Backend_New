using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;

namespace RMS.Application.Services;

// A discount already on the order, or one about to be. OrderItemID is null for a whole-order one.
public sealed record DiscountRow(Discount Discount, int? OrderItemID);

// A discount taken off automatically because the order no longer qualifies for it.
public sealed record RemovedDiscount(string Name, string Reason, decimal Amount, int? OrderItemID)
{
    public override string ToString() => $"{Name}: {Reason}";
}

// What is needed to judge a new discount on an open order. Lines are the non-voided ones; every
// Discount carries its ScopedMenuItems.
public sealed record DiscountSituation(
    IReadOnlyList<OrderItem> Lines, IReadOnlyList<DiscountRow> Applied,
    decimal TaxRate, decimal ReservationFee, decimal PaidSoFar);

// The one answer to "may this discount be used here", for the available list, both apply paths and
// the re-checks, together with the arithmetic they share with the recalculation.
public static class DiscountRules
{
    public const string RemovedAtPaymentCode = "DISCOUNT_REMOVED_RECHECK_TOTAL";
    public const string ExceedsPaidMessage =
        "Cannot apply discount: the amount already paid exceeds the new order total.";

    private static ErrorDto Fail(string code, string message) => new() { Code = code, Message = message };

    // No restriction rows means every item.
    public static List<OrderItem> EligibleLines(Discount d, IEnumerable<OrderItem> lines)
    {
        if (d.ScopedMenuItems.Count == 0) return lines.ToList();
        var ids = d.ScopedMenuItems.Select(s => s.MenuItemID).ToHashSet();
        return lines.Where(l => ids.Contains(l.MenuItemID)).ToList();
    }

    // Switched on and in date. Checked when a discount is listed or applied, never afterwards.
    public static ErrorDto? CheckOffer(Discount d, DateOnly today)
    {
        if (!d.IsActive)
            return Fail("DISCOUNT_INACTIVE", "This discount is not active.");
        if (d.DiscountCategory == DiscountCategory.Seasonal && (!d.ValidFrom.HasValue || !d.ValidTo.HasValue))
            return Fail("DISCOUNT_NOT_APPLICABLE", "Seasonal discount has no valid date range configured.");
        if (d.ValidFrom.HasValue && today < d.ValidFrom.Value)
            return Fail("DISCOUNT_NOT_STARTED", $"This discount starts on {d.ValidFrom.Value:yyyy-MM-dd}.");
        if (d.ValidTo.HasValue && today > d.ValidTo.Value)
            return Fail("DISCOUNT_EXPIRED", $"This discount expired on {d.ValidTo.Value:yyyy-MM-dd}.");
        return null;
    }

    // What depends on the items. line is the chosen one for a single-item discount, else null.
    public static ErrorDto? CheckLines(Discount d, IReadOnlyList<OrderItem> lines, OrderItem? line)
    {
        var eligible = EligibleLines(d, line == null ? lines : new[] { line });

        if (d.ScopedMenuItems.Count > 0 && eligible.Count == 0)
            return Fail("DISCOUNT_NOT_APPLICABLE", line == null
                ? "No item on this order is eligible for this discount."
                : "This item is not eligible for this discount.");

        if (d.DiscountCategory == DiscountCategory.Quantity)
        {
            // A single-item discount counts that line; a whole-order one the eligible units.
            var units = eligible.Sum(l => l.Quantity);
            var needed = d.MinQuantity ?? 0;
            if (!d.MinQuantity.HasValue || units < needed)
                return Fail("DISCOUNT_MIN_QUANTITY", line == null
                    ? $"Needs {needed} eligible items on the order (has {units})."
                    : $"Needs a quantity of {needed} on this item (has {units}).");
        }

        if (d.MinOrderAmount.HasValue && lines.Sum(BillingCalculator.LineTotal) < d.MinOrderAmount.Value)
            return Fail("DISCOUNT_MIN_ORDER",
                $"Needs an order of at least LKR {AuditEntry.Money(d.MinOrderAmount.Value)} before discounts.");

        return null;
    }

    // Would applying this discount be accepted? line is null for a whole-order discount.
    public static ErrorDto? Evaluate(DiscountSituation s, Discount d, OrderItem? line, DateOnly today)
    {
        var refused = CheckOffer(d, today) ?? CheckLines(d, s.Lines, line);
        if (refused != null) return refused;

        if (s.Applied.Any(r => r.Discount.DiscountID == d.DiscountID && r.OrderItemID == line?.OrderItemID))
            return Fail("DISCOUNT_ALREADY_APPLIED", line == null
                ? "This discount is already applied to the order."
                : "This discount is already applied to this item.");

        var rows = s.Applied.Append(new DiscountRow(d, line?.OrderItemID)).ToList();
        var amounts = Amounts(s.Lines, rows);

        // A full line or bill would only be re-split between its discounts: nothing more comes off.
        if (amounts[^1] <= 0 || amounts.Sum() <= Amounts(s.Lines, s.Applied).Sum())
            return Fail("DISCOUNT_NOTHING_LEFT", "There is nothing left for this discount to take off.");

        if (s.PaidSoFar > 0)
        {
            // The same sums the bill uses: capped per line, then at what is left of the bill.
            var subtotal = s.Lines.Sum(BillingCalculator.LineTotal);
            var itemTotal = s.Lines.Sum(l => Math.Min(
                rows.Select((r, i) => r.OrderItemID == l.OrderItemID ? amounts[i] : 0m).Sum(),
                BillingCalculator.LineTotal(l)));
            var orderTotal = Math.Min(
                rows.Select((r, i) => r.OrderItemID == null ? amounts[i] : 0m).Sum(), subtotal - itemTotal);
            var taxable = subtotal - itemTotal - orderTotal;
            var grand = taxable + Math.Round(taxable * s.TaxRate / 100m, 2) + s.ReservationFee;
            if (s.PaidSoFar > grand)
                return Fail("DISCOUNT_EXCEEDS_PAID_AMOUNT", ExceedsPaidMessage);
        }

        return null;
    }

    // The amount of every row, in the order given. Rows of voided lines get 0.
    public static decimal[] Amounts(IReadOnlyList<OrderItem> lines, IReadOnlyList<DiscountRow> rows)
    {
        var amounts = new decimal[rows.Count];
        var left = new Dictionary<OrderItem, decimal>();   // of each line, after its item discounts
        decimal itemTotal = 0;

        // Item discounts: scaled down together if they exceed their line.
        foreach (var line in lines)
        {
            var lineTotal = BillingCalculator.LineTotal(line);
            var own = Enumerable.Range(0, rows.Count)
                .Where(i => rows[i].OrderItemID == line.OrderItemID).ToList();

            foreach (var i in own)
                amounts[i] = Math.Round(Raw(rows[i].Discount, lineTotal), 2);

            var raw = own.Sum(i => amounts[i]);
            if (raw > lineTotal && own.Count > 0)
                foreach (var i in own)
                    amounts[i] = Math.Round(amounts[i] * (lineTotal / raw), 2);

            var taken = own.Sum(i => amounts[i]);
            itemTotal += taken;
            left[line] = Math.Max(0, lineTotal - taken);
        }

        var orderBase = lines.Sum(BillingCalculator.LineTotal) - itemTotal;
        var orderRows = Enumerable.Range(0, rows.Count).Where(i => rows[i].OrderItemID == null).ToList();
        var afterItems = new Dictionary<OrderItem, decimal>(left);

        // Restricted ones first: percentage of, or fixed amount capped at, the eligible items.
        decimal restricted = 0;
        foreach (var i in orderRows.Where(i => rows[i].Discount.ScopedMenuItems.Count > 0))
        {
            var d = rows[i].Discount;
            var eligible = EligibleLines(d, lines);
            var eligibleBase = eligible.Sum(l => afterItems[l]);
            var capacity = eligible.Sum(l => left[l]);   // not already taken by another one
            amounts[i] = Math.Round(Math.Min(Math.Min(Raw(d, eligibleBase), eligibleBase), capacity), 2);
            restricted += amounts[i];

            if (capacity > 0)
                foreach (var line in eligible)
                    left[line] = Math.Max(0, left[line] - amounts[i] * left[line] / capacity);
        }

        // Unrestricted ones, from the whole bill after item discounts, within what is still left.
        var open = orderRows.Where(i => rows[i].Discount.ScopedMenuItems.Count == 0).ToList();
        foreach (var i in open)
            amounts[i] = Math.Round(Raw(rows[i].Discount, orderBase), 2);

        var rawOpen = open.Sum(i => amounts[i]);
        var room = orderBase - restricted;
        if (rawOpen > room && open.Count > 0)
        {
            var scale = room > 0 ? room / rawOpen : 0;
            foreach (var i in open)
                amounts[i] = Math.Round(amounts[i] * scale, 2);
        }

        return amounts;
    }

    private static decimal Raw(Discount d, decimal baseAmount) =>
        d.DiscountType == DiscountType.Percentage ? baseAmount * (d.Value / 100m) : d.Value;
}
