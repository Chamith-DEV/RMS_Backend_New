namespace RMS.Domain.DEntities
{
    // Registration is optional system-wide (see Order.CustomerID). A Customer
    // row only ever gets created when a cashier chooses to register someone —
    // during a phone reservation (mandatory there) or, optionally, during a
    // walk-in or takeaway order.
    public class Customer
    {
        public int CustomerID { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string Phone { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
        public ICollection<Order> Orders { get; set; } = new List<Order>();
    }
}
