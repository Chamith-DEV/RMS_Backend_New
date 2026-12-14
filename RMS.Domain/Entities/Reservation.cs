namespace RMS.Domain.DEntities
{
    public enum ReservationStatus
    {
        Confirmed,
        CheckedIn,
        NoShow,
        Cancelled,
        Completed
    }

    public class Reservation
    {
        public int ReservationID { get; set; }

        public int CustomerID { get; set; }
        public Customer Customer { get; set; } = null!;

        public int TableID { get; set; }
        public RestaurantTable Table { get; set; } = null!;

        public int CreatedByStaffID { get; set; }
        public Staff CreatedByStaff { get; set; } = null!;

        public DateOnly ReservationDate { get; set; }
        public TimeOnly ReservationTime { get; set; }
        public ReservationStatus Status { get; set; } = ReservationStatus.Confirmed;
        public decimal ReservationFee { get; set; } = 0;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
