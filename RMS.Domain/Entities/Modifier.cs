namespace RMS.Domain.DEntities
{
    public class Modifier
    {
        public int ModifierID { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal ExtraPrice { get; set; }
        public Station Station { get; set; }

        public ICollection<MenuItemModifier> AvailableOn { get; set; } = new List<MenuItemModifier>();
        public ICollection<OrderItemModifier> OrderItemModifiers { get; set; } = new List<OrderItemModifier>();
    }

    public class MenuItemModifier
    {
        public int MenuItemID { get; set; }
        public MenuItem MenuItem { get; set; } = null!;

        public int ModifierID { get; set; }
        public Modifier Modifier { get; set; } = null!;
    }

    public class OrderItemModifier
    {
        public int OrderItemModifierID { get; set; }

        public int OrderItemID { get; set; }
        public OrderItem OrderItem { get; set; } = null!;

        public int ModifierID { get; set; }
        public Modifier Modifier { get; set; } = null!;

        public int Quantity { get; set; } = 1;
        public decimal PriceAtOrder { get; set; }
    }
}
