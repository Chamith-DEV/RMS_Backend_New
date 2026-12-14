namespace RMS.Domain.DEntities
{
    public enum KotStatus
    {
        New = 0,
        Accepted = 1,
        Ready = 2,
        Cancelled = 3,

        // PrintOnly kitchen mode: the ticket was printed at the station; no KDS workflow.
        Printed = 4
    }

    public class KitchenTicket
    {
        public int KOTID { get; set; }

        public int OrderID { get; set; }
        public Order Order { get; set; } = null!;

        public Station Station { get; set; }
        public KotStatus Status { get; set; } = KotStatus.New;

        public int? AcceptedByStaffID { get; set; }
        public Staff? AcceptedByStaff { get; set; }

        public DateTime SentAt { get; set; } = DateTime.UtcNow;
        public DateTime? AcceptedAt { get; set; }
        public DateTime? ReadyAt { get; set; }

        public int DailyKOTNumber { get; set; }
        public DateOnly KOTBusinessDate { get; set; }

        public ICollection<KitchenTicketItem> Items { get; set; } = new List<KitchenTicketItem>();
    }

    public class KitchenTicketItem
    {
        public int KitchenTicketItemID { get; set; }

        public int KOTID { get; set; }
        public KitchenTicket KitchenTicket { get; set; } = null!;

        public int OrderItemID { get; set; }
        public OrderItem OrderItem { get; set; } = null!;
    }
}
