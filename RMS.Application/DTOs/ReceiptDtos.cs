namespace RMS.Application.DTOs;

// A receipt is a frozen, immutable snapshot of what was charged —
// it should never change after payment, even if menu prices or tax
// rates change later. Every value here comes from the Payment row
// and its related Order/OrderItem records as they existed at the
// moment of payment, not recalculated fresh.
public class ReceiptDto
{
    public int ReceiptID { get; set; }         // same as PaymentID — the payment IS the receipt
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateTime IssuedAt { get; set; }

    // Restaurant info — hardcoded for now, configurable later
    public string RestaurantName { get; set; } = string.Empty;

    // Order info
    public int OrderID { get; set; }
    public string OrderType { get; set; } = string.Empty;
    public string? TableNumber { get; set; }
    public DateTime OrderDateTime { get; set; }

    // Customer
    public string? CustomerName { get; set; }

    // Staff
    public string ProcessedByStaffName { get; set; } = string.Empty;
    public string? CollectedByStaffName { get; set; }

    // Line items — frozen at the prices charged
    public List<ReceiptLineItemDto> LineItems { get; set; } = new();

    // Totals
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ReservationFee { get; set; }
    public decimal GrandTotal { get; set; }

    // Applied discounts
    public List<ReceiptDiscountDto> Discounts { get; set; } = new();

    // Payment
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;

    // Refunds issued against this payment
    public List<ReceiptRefundDto> Refunds { get; set; } = new();
    public decimal TotalRefunded { get; set; }
    public decimal NetPaid { get; set; } // GrandTotal - TotalRefunded

    public int DailyOrderNumber { get; set; }
    public DateOnly OrderBusinessDate { get; set; }

    // Split-payment fields
    public decimal PaymentAmount { get; set; }      // this payment's amount
    public int SplitPaymentCount { get; set; }      // total payments on this order
    public int SplitPaymentIndex { get; set; }      // 1-based index of this payment
    public decimal AmountPaidToDate { get; set; }   // payments up to and including this one
    public decimal RemainingBalance { get; set; }   // GrandTotal - AmountPaidToDate (never negative)
    public bool OrderFullyPaid { get; set; }

    // Cash payments, only on the receipt printed at payment time. From server memory, never
    // stored: null on a later reprint, for Card/QR, or when the server no longer has them.
    public decimal? CashReceived { get; set; }
    public decimal? ChangeDue { get; set; }
}

public class ReceiptLineItemDto
{
    public string MenuItemName { get; set; } = string.Empty;
    public string Station { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    // (UnitPrice + modifiers) * Quantity - ItemDiscount; 0 when voided.
    // Not the same as OrderItemDto.LineTotal (before discounts), on purpose.
    public decimal LineTotal { get; set; }
    public decimal ItemDiscount { get; set; }
    public bool IsVoided { get; set; }
    public List<ReceiptModifierDto> Modifiers { get; set; } = new();
}

public class ReceiptModifierDto
{
    public string Name { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal PriceAtOrder { get; set; }
}

public class ReceiptDiscountDto
{
    public string Name { get; set; } = string.Empty;
    public decimal AmountApplied { get; set; }
}

public class ReceiptRefundDto
{
    public int RefundID { get; set; }
    public decimal Amount { get; set; }
    public string? Reason { get; set; }
    public string ApprovedByStaffName { get; set; } = string.Empty;
    public DateTime RefundDate { get; set; }
}