namespace RMS.Domain.DEntities
{
    public enum TableStatus
    {
        Available,
        Occupied,
        Reserved,
        Cleaning
    }

    public class RestaurantTable
    {
        public int TableID { get; set; }
        public string TableNumber { get; set; } = string.Empty;
        public string? Section { get; set; }
        public TableStatus Status { get; set; } = TableStatus.Available;

        public byte[]? RowVersion { get; set; }

        public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
        public ICollection<DineInOrder> DineInOrders { get; set; } = new List<DineInOrder>();
    }
}
