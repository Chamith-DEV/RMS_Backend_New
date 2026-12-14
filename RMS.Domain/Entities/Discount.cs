namespace RMS.Domain.DEntities;


public enum DiscountCategory
{
    Seasonal,
    BankCard,
    Quantity,
    Manual
}

public enum DiscountType
{
    Percentage,
    FixedAmount
}

// A single table covers all your discount kinds — seasonal, card/bank,
// quantity, and ad-hoc manager discounts — because they share the same
// shape (name, type, value) and only differ in which condition fields
// are populated. Only the relevant fields get set per category; the
// rest stay null.
public class Discount
{
    public int DiscountID { get; set; }
    public string Name { get; set; } = string.Empty;

    public DiscountCategory DiscountCategory { get; set; }
    public DiscountType DiscountType { get; set; }
    public decimal Value { get; set; } // percentage (e.g. 10) or fixed amount

    // Seasonal only
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }

    // BankCard only — e.g. "HNB", "Commercial Bank"
    public string? BankName { get; set; }

    // Quantity only — e.g. 3 for "buy 3+"
    public int? MinQuantity { get; set; }

    // Optional floor on any category — order must total at least this
    public decimal? MinOrderAmount { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<DiscountMenuItem> ScopedMenuItems { get; set; } = new List<DiscountMenuItem>();
    public ICollection<OrderDiscount> OrderDiscounts { get; set; } = new List<OrderDiscount>();
}

// Optional scoping — if empty, the discount applies restaurant-wide.
// If populated, it only qualifies for these specific menu items
// (e.g. a quantity discount that only applies to Beverages).
public class DiscountMenuItem
{
    public int DiscountID { get; set; }
    public Discount Discount { get; set; } = null!;

    public int MenuItemID { get; set; }
    public MenuItem MenuItem { get; set; } = null!;
}

// The actual record of a discount being used on a real order.
// This is what makes Payment.DiscountAmount traceable instead of just
// being a number someone typed in — every discount used has a row here
// showing which Discount, on which Order, applied by which Staff.
public class OrderDiscount
{
    public int OrderDiscountID { get; set; }

    public int OrderID { get; set; }
    public Order Order { get; set; } = null!;

    public int DiscountID { get; set; }
    public Discount Discount { get; set; } = null!;

    public int AppliedByStaffID { get; set; }
    public Staff AppliedByStaff { get; set; } = null!;

    public decimal AmountApplied { get; set; }
    public DateTime AppliedAt { get; set; } = DateTime.UtcNow;
}

