namespace RMS.Domain.DEntities
{
    public class StockAdjustment
    {
        public int AdjustmentID { get; set; }

        public int ItemID { get; set; }
        public InventoryItem Item { get; set; } = null!;

        public int AdjustedByStaffID { get; set; }
        public Staff AdjustedByStaff { get; set; } = null!;

        public decimal QuantityChange { get; set; }
        public string? Reason { get; set; }
        public DateTime AdjustmentDate { get; set; } = DateTime.UtcNow;
    }
}
