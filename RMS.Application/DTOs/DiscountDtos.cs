namespace RMS.Application.DTOs;

public class CreateDiscountDto
{
    public string Name { get; set; } = string.Empty;
    public string DiscountCategory { get; set; } = string.Empty;
    public string DiscountType { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public bool IsActive { get; set; } = true;
    public string? BankName { get; set; }
    public int? MinQuantity { get; set; }
    public decimal? MinOrderAmount { get; set; }
    public List<int>? MenuItemIDs { get; set; }   // empty or null: all items
}

public class UpdateDiscountDto
{
    public string Name { get; set; } = string.Empty;
    public string DiscountCategory { get; set; } = string.Empty;
    public string DiscountType { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public string? BankName { get; set; }
    public int? MinQuantity { get; set; }
    public decimal? MinOrderAmount { get; set; }
    public bool IsActive { get; set; }
    public List<int>? MenuItemIDs { get; set; }   // null: leave as it is; empty: all items
}

public class DiscountDto
{
    public int DiscountID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DiscountCategory { get; set; } = string.Empty;
    public string DiscountType { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }
    public bool IsExpired { get; set; }
    public string? BankName { get; set; }
    public int? MinQuantity { get; set; }
    public decimal? MinOrderAmount { get; set; }
    public bool IsActive { get; set; }
    public List<int> MenuItemIDs { get; set; } = new();       // empty: all items
    public List<string> MenuItemNames { get; set; } = new();
}
