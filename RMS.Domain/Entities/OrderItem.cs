namespace RMS.Domain.DEntities;

public class OrderItem
{
    public int OrderItemID { get; set; }

    public int OrderID { get; set; }
    public Order Order { get; set; } = null!;

    public int MenuItemID { get; set; }
    public MenuItem MenuItem { get; set; } = null!;

    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string? SpecialInstructions { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Void support — used when an item is removed AFTER it's already
    // been sent to the kitchen (a KitchenTicketItem exists for it).
    // The row is kept, not deleted, so there's a full audit trail and
    // the KDS screen can flag it as cancelled instead of it just
    // silently disappearing while the kitchen might be cooking it.
    public bool IsVoided { get; set; } = false;
    public int? VoidedByStaffID { get; set; }
    public Staff? VoidedByStaff { get; set; }
    public string? VoidReason { get; set; }
    public DateTime? VoidedAt { get; set; }

    public ICollection<OrderItemModifier> Modifiers { get; set; } = new List<OrderItemModifier>();
    public ICollection<OrderItemDiscount> ItemDiscounts { get; set; } = new List<OrderItemDiscount>();

    // No direct KitchenTicketID here — see KitchenTicketItem. An item
    // with a cross-station modifier can end up on two tickets, so this
    // has to be a many-to-many bridge, not a single FK.
    public ICollection<KitchenTicketItem> KitchenTicketItems { get; set; } = new List<KitchenTicketItem>();
}

