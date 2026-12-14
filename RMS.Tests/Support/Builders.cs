using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Tests.Support;

// Fluent seed helpers. Every number in a test is written out where it is used, so a test reads as a worked example.
// Seeded by the model itself: staff 1 Admin, 2 Cashier, 3 Waiter, 4 Kitchen; tables 1..3; active tax "Default (No Tax)" 0 %.
public sealed class OrderBuilder
{
    private bool _dineIn;
    private int _staffId = 3;
    private string? _taxName = "No Tax";
    private decimal? _taxRate = 0m;
    private int? _reservationId;
    private DateTime? _paidAt;
    private string _invoice = string.Empty;
    private decimal _total;
    private (decimal sub, decimal item, decimal order, decimal tax, decimal fee)? _snapshot;
    private readonly List<(decimal price, int qty, decimal modExtra, int modQty, bool voided)> _items = new();
    private readonly List<(int itemIndex, DiscountType type, decimal value, decimal applied)> _itemDiscounts = new();
    private readonly List<(DiscountType type, decimal value, decimal applied)> _orderDiscounts = new();
    private readonly List<Payment> _payments = new();

    public OrderBuilder DineIn() { _dineIn = true; return this; }
    public OrderBuilder ByStaff(int staffId) { _staffId = staffId; return this; }
    public OrderBuilder Invoice(string number) { _invoice = number; return this; }
    public OrderBuilder WithTax(string name, decimal rate) { _taxName = name; _taxRate = rate; return this; }
    // An order created before the tax snapshot existed: no TaxName, no TaxRate.
    public OrderBuilder LegacyTax() { _taxName = null; _taxRate = null; return this; }
    public OrderBuilder ForReservation(int reservationId) { _reservationId = reservationId; return this; }

    public OrderBuilder Item(decimal price, int qty = 1, decimal modifierExtra = 0m, int modifierQty = 1, bool voided = false)
    {
        _items.Add((price, qty, modifierExtra, modifierQty, voided));
        return this;
    }

    // Discount on the LAST added item. `applied` is the stored amount (what CalculateAsync reads);
    // RecalculateDiscountsAsync recomputes it from type and value.
    public OrderBuilder ItemDiscount(DiscountType type, decimal value, decimal applied = 0m)
    {
        _itemDiscounts.Add((_items.Count - 1, type, value, applied));
        return this;
    }

    public OrderBuilder OrderDiscount(DiscountType type, decimal value, decimal applied = 0m)
    {
        _orderDiscounts.Add((type, value, applied));
        return this;
    }

    public OrderBuilder PaidAt(DateTime utc) { _paidAt = utc; return this; }
    // Stored grand total (only paid orders with a snapshot read it back).
    public OrderBuilder Total(decimal total) { _total = total; return this; }

    // The closing snapshot written when an order is fully paid.
    public OrderBuilder Snapshot(decimal subtotal, decimal itemDiscount, decimal orderDiscount, decimal taxAmount, decimal fee = 0m)
    {
        _snapshot = (subtotal, itemDiscount, orderDiscount, taxAmount, fee);
        return this;
    }

    public OrderBuilder Payment(decimal amount, DateTime whenUtc, PaymentMethod method = PaymentMethod.Cash,
        decimal tax = 0m, decimal discount = 0m, decimal fee = 0m,
        PaymentStatus status = PaymentStatus.Completed, int processedBy = 2)
    {
        _payments.Add(new Payment
        {
            Amount = amount, PaymentDate = whenUtc, PaymentMethod = method, TaxAmount = tax,
            DiscountAmount = discount, ReservationFee = fee, PaymentStatus = status, ProcessedByStaffID = processedBy
        });
        return this;
    }

    public Order Build(RMSDbContext db)
    {
        Order order = _dineIn ? new DineInOrder { TableID = 1 } : new TakeawayOrder();
        order.CreatedByStaffID = _staffId;
        order.TaxName = _taxName;
        order.TaxRate = _taxRate;
        order.ReservationID = _reservationId;
        order.InvoiceNumber = _invoice;
        order.PaidAt = _paidAt;
        order.TotalAmount = _total;
        if (_snapshot is { } s)
        {
            order.Subtotal = s.sub; order.ItemDiscountTotal = s.item; order.OrderDiscountTotal = s.order;
            order.TaxAmount = s.tax; order.ReservationFee = s.fee;
        }

        var built = new List<OrderItem>();
        foreach (var i in _items)
        {
            var item = new OrderItem { MenuItemID = 1, Quantity = i.qty, UnitPrice = i.price, IsVoided = i.voided };
            if (i.modExtra != 0m)
                item.Modifiers.Add(new OrderItemModifier { ModifierID = 1, Quantity = i.modQty, PriceAtOrder = i.modExtra });
            built.Add(item);
            order.OrderItems.Add(item);
        }

        foreach (var d in _itemDiscounts)
            built[d.itemIndex].ItemDiscounts.Add(new OrderItemDiscount
            {
                Discount = NewDiscount(d.type, d.value), AppliedByStaffID = 2, AmountApplied = d.applied
            });

        foreach (var p in _payments) order.Payments.Add(p);

        db.Add(order);
        db.SaveChanges();

        foreach (var d in _orderDiscounts)
            db.OrderDiscounts.Add(new OrderDiscount
            {
                Order = order, Discount = NewDiscount(d.type, d.value), AppliedByStaffID = 2, AmountApplied = d.applied
            });
        db.SaveChanges();
        return order;
    }

    private static Discount NewDiscount(DiscountType type, decimal value) => new()
    {
        Name = $"Test {type} {value}", DiscountCategory = DiscountCategory.Manual, DiscountType = type, Value = value
    };
}

public static class Seed
{
    public static OrderBuilder Order() => new();

    public static Refund Refund(RMSDbContext db, int paymentId, decimal amount, DateTime whenUtc)
    {
        var r = new Refund { PaymentID = paymentId, Amount = amount, RefundDate = whenUtc, ApprovedByStaffID = 1, Reason = "test" };
        db.Refunds.Add(r);
        db.SaveChanges();
        return r;
    }

    public static Reservation Reservation(RMSDbContext db, decimal fee)
    {
        var customer = new Customer { Name = "Test Customer", Phone = "0771234567" };
        db.Customers.Add(customer);
        db.SaveChanges();
        var r = new Reservation
        {
            CustomerID = customer.CustomerID, TableID = 1, CreatedByStaffID = 2,
            ReservationDate = new DateOnly(2026, 11, 18), ReservationTime = new TimeOnly(19, 0), ReservationFee = fee
        };
        db.Reservations.Add(r);
        db.SaveChanges();
        return r;
    }
}
