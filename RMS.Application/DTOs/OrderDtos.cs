namespace RMS.Application.DTOs;

// ---------------------------------------------------------------
// REQUEST DTOs — what the API accepts
// ---------------------------------------------------------------

public class CreateDineInOrderDto
{
    public int TableID { get; set; }
    public int? CustomerID { get; set; } // optional — walk-ins don't have to register
    public int? ReservationID { get; set; } // set if customer checked in from a reservation
    // Admin only: start a walk-in order on a table held for a booking.
    public bool OverrideReservation { get; set; }
}

public class CreateTakeawayOrderDto
{
    public int? CustomerID { get; set; }
}

public class AddOrderItemDto
{
    public int MenuItemID { get; set; }
    public int Quantity { get; set; } = 1;
    public string? SpecialInstructions { get; set; }
    public List<AddOrderItemModifierDto> Modifiers { get; set; } = new();
}

public class AddOrderItemModifierDto
{
    public int ModifierID { get; set; }
    public int Quantity { get; set; } = 1;
}

// POST /api/orders/price-preview: amounts for items that are not saved yet. Before discounts and
// tax; the saved order and its bill are what is charged.
public class PricePreviewDto
{
    public List<PricePreviewLineDto> Lines { get; set; } = new(); // same order as the request
    public decimal Subtotal { get; set; }
}

public class PricePreviewLineDto
{
    public int MenuItemID { get; set; }
    public decimal LineTotal { get; set; }
}

public class SetOrderCustomerDto
{
    public int? CustomerID { get; set; } // null removes the customer
}

public class VoidOrderItemDto
{
    public string Reason { get; set; } = string.Empty;
}

public class CancelOrderDto
{
    // Optional. Nullable so that model validation does not reject an empty value.
    public string? Reason { get; set; }
}

// ---------------------------------------------------------------
// RESPONSE DTOs — what the API returns
// ---------------------------------------------------------------

public class OrderDto
{
    public int OrderID { get; set; }
    public int DailyOrderNumber { get; set; }      // NEW
    public DateOnly OrderBusinessDate { get; set; } // NEW
    public string OrderType { get; set; } = string.Empty;
    public string? TableNumber { get; set; }
    public int? CustomerID { get; set; }
    public string? CustomerName { get; set; }
    public int CreatedByStaffID { get; set; }
    public string CreatedByStaffName { get; set; } = string.Empty;
    public DateTime OrderDateTime { get; set; }
    public decimal TotalAmount { get; set; }
    public bool IsPaid { get; set; }
    public decimal AmountPaid { get; set; }
    public bool IsCancelled { get; set; }
    public string? CancelReason { get; set; }
    public string? InvoiceNumber { get; set; }   // null until the first payment
    public DateTime? PaidAt { get; set; }
    public List<OrderItemDto> Items { get; set; } = new();
    public List<KitchenTicketSummaryDto> KitchenTickets { get; set; } = new();
}

public class OrderItemDto
{
    public int OrderItemID { get; set; }
    public int MenuItemID { get; set; }
    public string MenuItemName { get; set; } = string.Empty;
    public string Station { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    // (UnitPrice + modifiers) x Quantity, BEFORE discounts; 0 when voided. The non-voided lines
    // add up to the bill's subtotal. Not the same as ReceiptLineItemDto.LineTotal, on purpose.
    public decimal LineTotal { get; set; }
    public string? SpecialInstructions { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsVoided { get; set; }
    public string? VoidReason { get; set; }
    public bool SentToKitchen { get; set; } // true if a KitchenTicketItem exists
    public List<OrderItemModifierDto> Modifiers { get; set; } = new();
}

public class OrderItemModifierDto
{
    public int ModifierID { get; set; }
    public string ModifierName { get; set; } = string.Empty;
    public string Station { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal PriceAtOrder { get; set; }
}

public class KitchenTicketSummaryDto
{
    public int KOTID { get; set; }
    public string Station { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
}

// ---------------------------------------------------------------
// ORDER HISTORY - closed (paid or cancelled) orders for one business day
// ---------------------------------------------------------------

public class OrderHistoryItemDto
{
    public int OrderID { get; set; }
    public int DailyOrderNumber { get; set; }
    public DateOnly OrderBusinessDate { get; set; }
    public string OrderType { get; set; } = string.Empty;
    public string? TableNumber { get; set; }
    public string? CustomerName { get; set; }
    public string? InvoiceNumber { get; set; }
    public string Status { get; set; } = string.Empty; // Paid | Cancelled
    public decimal GrandTotal { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal TotalRefunded { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? CancelledAt { get; set; }
}

public class VoidItemResultDto
{
    public string Message { get; set; } = string.Empty;
    public List<string> RemovedDiscounts { get; set; } = new();   // "name: reason"
}
