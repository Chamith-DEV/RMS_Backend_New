namespace RMS.Domain.DEntities;

// A GRN reversal is a compensating record — it never deletes or edits
// the original GRN. Instead it creates a new row (here) that records
// the correction event, and writes a StockAdjustment row per item to
// bring the stock quantity back down. The original GRN stays untouched
// as the permanent historical record of what was received.
public class GrnReversal
{
    public int ReversalID { get; set; }

    public int GRNID { get; set; }
    public GRN GRN { get; set; } = null!;

    public int ReversedByStaffID { get; set; }
    public Staff ReversedByStaff { get; set; } = null!;

    public string Reason { get; set; } = string.Empty;
    public DateTime ReversedAt { get; set; } = DateTime.UtcNow;

    public ICollection<GrnReversalItem> Items { get; set; } = new List<GrnReversalItem>();
}

// One row per inventory item that was reversed.
public class GrnReversalItem
{
    public int GrnReversalItemID { get; set; }

    public int ReversalID { get; set; }
    public GrnReversal Reversal { get; set; } = null!;

    public int ItemID { get; set; }
    public InventoryItem Item { get; set; } = null!;

    public decimal QuantityReversed { get; set; }
}