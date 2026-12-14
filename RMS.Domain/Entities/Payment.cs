namespace RMS.Domain.DEntities
{
    public enum PaymentMethod
    {
        Cash,
        Card,
        QR
    }

    public enum PaymentStatus
    {
        Completed,
        Refunded
    }

    public class Payment
    {
        public int PaymentID { get; set; }

        public int OrderID { get; set; }
        public Order Order { get; set; } = null!;

        public int ProcessedByStaffID { get; set; }
        public Staff ProcessedByStaff { get; set; } = null!;

        public int? CollectedByStaffID { get; set; }
        public Staff? CollectedByStaff { get; set; }

        public decimal Amount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal ReservationFee { get; set; } = 0;
        public PaymentMethod PaymentMethod { get; set; }
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Completed;
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        public int? ShiftID { get; set; }
        public CashierShift? Shift { get; set; }
    }
}
