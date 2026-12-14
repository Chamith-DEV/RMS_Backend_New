namespace RMS.Domain.DEntities
{
    public enum Department
    {
        Kitchen,
        Bar,
        Other
    }

    public class StockIssue
    {
        public int StockIssueID { get; set; }

        public Department Department { get; set; }

        public int IssuedByStaffID { get; set; }
        public Staff IssuedByStaff { get; set; } = null!;

        public DateTime IssuedDate { get; set; } = DateTime.UtcNow;

        public ICollection<StockIssueItem> Items { get; set; } = new List<StockIssueItem>();
    }

    public class StockIssueItem
    {
        public int StockIssueItemID { get; set; }

        public int StockIssueID { get; set; }
        public StockIssue StockIssue { get; set; } = null!;

        public int ItemID { get; set; }
        public InventoryItem Item { get; set; } = null!;

        public decimal Quantity { get; set; }
    }
}
