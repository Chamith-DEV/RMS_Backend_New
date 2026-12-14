namespace RMS.Application.DTOs;

// ---------------------------------------------------------------
// INVENTORY ITEM
// ---------------------------------------------------------------

public class InventoryItemDto
{
    public int ItemID { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal StockQuantity { get; set; }
    public decimal ReorderLevel { get; set; }
    public bool IsLowStock { get; set; } // StockRules.Low: active and StockQuantity < ReorderLevel
    public decimal Shortfall { get; set; } // ReorderLevel - StockQuantity, never below 0
    public int SupplierID { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class CreateInventoryItemDto
{
    public string ItemCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal ReorderLevel { get; set; }
    public int SupplierID { get; set; }
}

public class UpdateInventoryItemDto
{
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal ReorderLevel { get; set; }
    public int SupplierID { get; set; }
}

// ---------------------------------------------------------------
// SUPPLIER
// ---------------------------------------------------------------

public class SupplierDto
{
    public int SupplierID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; }
}

// Used for create and edit. Name is nullable so a missing value reaches the service validation
// ({message, code}) instead of the automatic model-state 400.
public class CreateSupplierDto
{
    public string? Name { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
}

// ---------------------------------------------------------------
// GRN — Goods Received Note (stock IN)
// ---------------------------------------------------------------

public class GrnDto
{
    public int GRNID { get; set; }
    public int SupplierID { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public string ReceivedByStaffName { get; set; } = string.Empty;
    public DateTime ReceivedDate { get; set; }
    public string? Notes { get; set; }
    public List<GrnItemDto> Items { get; set; } = new();
    public decimal TotalCost { get; set; }
}

public class GrnItemDto
{
    public int GRNItemID { get; set; }
    public int ItemID { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public string ItemCode { get; set; } = string.Empty;
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }
}

public class CreateGrnDto
{
    public int SupplierID { get; set; }
    public string? Notes { get; set; }
    public List<CreateGrnItemDto> Items { get; set; } = new();
}

public class CreateGrnItemDto
{
    public int ItemID { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
}

// ---------------------------------------------------------------
// STOCK ISSUE — stock OUT to Kitchen/Bar/Other
// ---------------------------------------------------------------

public class StockIssueDto
{
    public int StockIssueID { get; set; }
    public string Department { get; set; } = string.Empty;
    public string IssuedByStaffName { get; set; } = string.Empty;
    public DateTime IssuedDate { get; set; }
    public List<StockIssueItemDto> Items { get; set; } = new();
}

public class StockIssueItemDto
{
    public int StockIssueItemID { get; set; }
    public int ItemID { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public string ItemCode { get; set; } = string.Empty;
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
}

public class CreateStockIssueDto
{
    public string Department { get; set; } = "Kitchen"; // "Kitchen", "Bar", "Other"
    public List<CreateStockIssueItemDto> Items { get; set; } = new();
}

public class CreateStockIssueItemDto
{
    public int ItemID { get; set; }
    public decimal Quantity { get; set; }
}

// ---------------------------------------------------------------
// STOCK ADJUSTMENT — manual corrections
// ---------------------------------------------------------------

public class StockAdjustmentDto
{
    public int AdjustmentID { get; set; }
    public int ItemID { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public string AdjustedByStaffName { get; set; } = string.Empty;
    public decimal QuantityChange { get; set; }
    public string? Reason { get; set; }
    public DateTime AdjustmentDate { get; set; }
}

public class CreateStockAdjustmentDto
{
    public int ItemID { get; set; }
    public decimal QuantityChange { get; set; } // positive = found extra, negative = lost/spoiled
    public string? Reason { get; set; }
}