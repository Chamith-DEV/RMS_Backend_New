namespace RMS.Domain.DEntities
{
    public class InventoryItem
    {
        public int ItemID { get; set; }
        public string ItemCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Category { get; set; }
        public string UnitOfMeasure { get; set; } = string.Empty;
        public decimal ReorderLevel { get; set; }
        public decimal StockQuantity { get; set; }
        public bool IsActive { get; set; } = true;

        public int SupplierID { get; set; }
        public Supplier Supplier { get; set; } = null!;

        public byte[]? RowVersion { get; set; }

        public ICollection<GRNItem> GRNItems { get; set; } = new List<GRNItem>();
        public ICollection<StockIssueItem> StockIssueItems { get; set; } = new List<StockIssueItem>();
        public ICollection<StockAdjustment> StockAdjustments { get; set; } = new List<StockAdjustment>();
    }
}
