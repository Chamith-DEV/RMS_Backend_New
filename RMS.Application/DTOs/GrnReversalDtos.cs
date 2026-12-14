namespace RMS.Application.DTOs;

public class GrnReversalDto
{
    public int ReversalID { get; set; }
    public int OriginalGRNID { get; set; }
    public string ReversedByStaffName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTime ReversedAt { get; set; }
    public List<GrnReversalItemDto> Items { get; set; } = new();
}

public class GrnReversalItemDto
{
    public int ItemID { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public string ItemCode { get; set; } = string.Empty;
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal QuantityReversed { get; set; }
    public decimal StockQuantityAfter { get; set; }
}

public class CreateGrnReversalDto
{
    public string Reason { get; set; } = string.Empty;

    // Optional — if empty, ALL items in the GRN are fully reversed.
    // If populated, only the specified items/quantities are reversed
    // (partial reversal — e.g. received 100 units but only 90 were wrong).
    public List<CreateGrnReversalItemDto> Items { get; set; } = new();
}

public class CreateGrnReversalItemDto
{
    public int ItemID { get; set; }
    public decimal QuantityToReverse { get; set; }
}