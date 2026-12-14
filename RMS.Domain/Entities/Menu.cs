namespace RMS.Domain.DEntities
{
    public enum Station
    {
        Kitchen,
        Bar
    }

    public class MenuCategory
    {
        public int CategoryID { get; set; }
        public string Name { get; set; } = string.Empty;

        public ICollection<MenuItem> MenuItems { get; set; } = new List<MenuItem>();
    }

    public class MenuItem
    {
        public int MenuItemID { get; set; }

        public int CategoryID { get; set; }
        public MenuCategory Category { get; set; } = null!;

        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public Station Station { get; set; }
        public bool IsAvailable { get; set; } = true;

        public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
        public ICollection<MenuItemModifier> AllowedModifiers { get; set; } = new List<MenuItemModifier>();
    }
}
