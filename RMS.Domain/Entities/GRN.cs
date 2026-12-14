namespace RMS.Domain.DEntities
{
    public class GRN
    {
        public int GRNID { get; set; }

        public int SupplierID { get; set; }
        public Supplier Supplier { get; set; } = null!;

        // The name as it was when the goods were received, so renaming a supplier does not
        // rewrite history. Null only for rows written by an older version.
        public string? SupplierName { get; set; }

        public int ReceivedByStaffID { get; set; }
        public Staff ReceivedByStaff { get; set; } = null!;

        public DateTime ReceivedDate { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }

        public ICollection<GRNItem> Items { get; set; } = new List<GRNItem>();
    }

    public class GRNItem
    {
        public int GRNItemID { get; set; }

        public int GRNID { get; set; }
        public GRN GRN { get; set; } = null!;

        public int ItemID { get; set; }
        public InventoryItem Item { get; set; } = null!;

        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
    }
}
