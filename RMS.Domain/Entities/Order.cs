namespace RMS.Domain.DEntities;


// Supertype: shared data for every order regardless of type.
// Mapped Table-Per-Type (TPT) — see RMSDbContext.OnModelCreating.
// No status field on purpose: "paid" is inferred from whether a
// completed Payment exists for this order, not stored redundantly here.
public abstract class Order
{
    public int OrderID { get; set; }

    public int CreatedByStaffID { get; set; }
    public Staff CreatedByStaff { get; set; } = null!;

    // Optional — most walk-in / takeaway customers are never registered.
    public int? CustomerID { get; set; }
    public Customer? Customer { get; set; }

    // Set only when this order originated from a phone reservation.
    public int? ReservationID { get; set; }
    public Reservation? Reservation { get; set; }

    public DateTime OrderDateTime { get; set; } = DateTime.UtcNow;

    // Sum of OrderItems + their OrderItemModifiers. Recalculated by the
    // Application layer whenever items/modifiers change.
    public decimal TotalAmount { get; set; }

    // Human-readable counter for restaurant-facing display.
    // Resets to 1 at the start of each business day.
    // Separate from OrderID which is globally unique and never resets.
    public int DailyOrderNumber { get; set; }
    public DateOnly OrderBusinessDate { get; set; }

    public string InvoiceNumber { get; set; } = string.Empty;

    // Set when the order is fully paid (PaidSoFar >= GrandTotal).
    // Null means the order is still open.
    public DateTime? PaidAt { get; set; }

    // Set when an unpaid order is cancelled (mistake, walk-out). A cancelled order
    // is never deleted: it keeps its items and tickets for the audit trail.
    // Cancel is only allowed while the order has no completed payments.
    public DateTime? CancelledAt { get; set; }
    public int? CancelledByStaffID { get; set; }
    public Staff? CancelledByStaff { get; set; }
    public string? CancelReason { get; set; }

    // Snapshot of billing totals captured at close time.
    // Null on legacy orders that existed before this feature.
    public decimal? Subtotal { get; set; }
    public decimal? ItemDiscountTotal { get; set; }
    public decimal? OrderDiscountTotal { get; set; }
    public decimal? TaxRate { get; set; }

    // Tax snapshot taken when the order is created ("No Tax" with rate 0 when none is active).
    // THIS is the marker for "the order has its own tax snapshot": null means a legacy order
    // created before the snapshot existed, which keeps using the current rate until it is paid.
    // (TaxRate alone cannot be the marker: it is also written at the closing payment.)
    public string? TaxName { get; set; }
    public decimal? TaxAmount { get; set; }
    public decimal? ReservationFee { get; set; }

    // Concurrency guard — a waiter adding an item and a cashier billing
    // the same order at nearly the same moment is a real multi-POS race
    // condition. This makes EF Core reject the second save instead of
    // silently losing one of the two changes.
    public byte[]? RowVersion { get; set; }

    public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
    public ICollection<KitchenTicket> KitchenTickets { get; set; } = new List<KitchenTicket>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
}

public class DineInOrder : Order
{
    public int TableID { get; set; }
    public RestaurantTable Table { get; set; } = null!;
}

// Deliberately empty beyond the base Order — its only job is to mark
// "this order is a takeaway", which drives the payment-before-KOT rule
// in the Application layer.
public class TakeawayOrder : Order
{
}
