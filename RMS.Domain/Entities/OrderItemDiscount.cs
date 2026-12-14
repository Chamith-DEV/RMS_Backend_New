namespace RMS.Domain.DEntities;

// Mirrors the existing OrderDiscount entity but links to a specific
// OrderItem instead of the whole Order. Stores a frozen AmountApplied
// snapshot so historical accuracy is preserved even if the discount
// changes later.
public class OrderItemDiscount
{
    public int OrderItemDiscountID { get; set; }

    public int OrderItemID { get; set; }
    public OrderItem OrderItem { get; set; } = null!;

    public int DiscountID { get; set; }
    public Discount Discount { get; set; } = null!;

    public int AppliedByStaffID { get; set; }
    public Staff AppliedByStaff { get; set; } = null!;

    public decimal AmountApplied { get; set; }
    public DateTime AppliedAt { get; set; } = DateTime.UtcNow;
}
