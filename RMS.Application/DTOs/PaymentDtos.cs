namespace RMS.Application.DTOs;

// ---------------------------------------------------------------
// BILL PREVIEW — shown before payment is taken
// ---------------------------------------------------------------

public class BillPreviewDto
{
    public int OrderID { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }

    // Now backend-calculated from the active TaxSetting
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ReservationFee { get; set; }
    public decimal GrandTotal { get; set; }

    public decimal TotalAlreadyPaid { get; set; }
    public decimal RemainingAmount { get; set; }

    public string TaxSettingName { get; set; } = string.Empty;
    public List<AppliedDiscountDto> AppliedDiscounts { get; set; } = new();

    // Item-level discounts on non-voided items.
    public List<AppliedItemDiscountDto> ItemDiscounts { get; set; } = new();
}

// Internal model returned by IBillingCalculator — captures every derived
// figure in one place so no method recalculates it independently.
public class OrderBillTotals
{
    public int OrderID { get; set; }
    public decimal Subtotal { get; set; }
    public decimal ItemDiscountTotal { get; set; }
    public decimal OrderDiscountTotal { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ReservationFee { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PaidSoFar { get; set; }
    public decimal Remaining { get; set; }
    public string TaxSettingName { get; set; } = string.Empty;
}

public class AppliedDiscountDto
{
    public int DiscountID { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal AmountApplied { get; set; }
    public int OrderDiscountID { get; set; }
}

public class AppliedItemDiscountDto
{
    public int OrderItemDiscountID { get; set; }
    public int OrderItemID { get; set; }
    public string MenuItemName { get; set; } = string.Empty;
    public int DiscountID { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal AmountApplied { get; set; }
}

// Body shape { message } used by several actions; documentation type for OpenAPI.
public class MessageDto
{
    public string Message { get; set; } = string.Empty;
}

// Body shape of POST /api/orders/{id}/send-to-kitchen; documentation type for OpenAPI.
public class SendToKitchenResultDto
{
    public string Message { get; set; } = string.Empty;
    public List<KitchenTicketDto> Tickets { get; set; } = new();
}

// ---------------------------------------------------------------
// APPLY DISCOUNT
// ---------------------------------------------------------------

public class ApplyDiscountDto
{
    public int DiscountID { get; set; }
}

// ---------------------------------------------------------------
// AVAILABLE DISCOUNTS — what qualifies right now for this order
// ---------------------------------------------------------------

public class AvailableDiscountDto
{
    public int DiscountID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DiscountCategory { get; set; } = string.Empty;
    public string DiscountType { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public bool Available { get; set; }
    public string? UnavailableCode { get; set; }     // the code apply would answer
    public string? UnavailableReason { get; set; }
}

// ---------------------------------------------------------------
// PROCESS PAYMENT
// ---------------------------------------------------------------

public class ProcessPaymentDto
{
    public string PaymentMethod { get; set; } = string.Empty; // "Cash", "Card", "QR"
    public string? BankName { get; set; }
    public int? CollectedByStaffID { get; set; }

    // Optional. When sent it must equal the remaining balance (lower: PAYMENT_AMOUNT_TOO_LOW,
    // higher: PAYMENT_EXCEEDS_REMAINING). When absent the remaining balance is charged, as before.
    public decimal? Amount { get; set; }

    // Cash received. Required for Cash, ignored for Card and QR. Not stored.
    public decimal? AmountTendered { get; set; }
}

public class ProcessPartialPaymentDto
{
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public int? CollectedByStaffID { get; set; }

    // Cash received. Required for Cash, ignored for Card and QR. Not stored.
    public decimal? AmountTendered { get; set; }
}

public class PaymentDto
{
    public int PaymentID { get; set; }
    public int OrderID { get; set; }
    public decimal Amount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string InvoiceNumber { get; set; } = string.Empty;
    public decimal ReservationFee { get; set; }
    public string ProcessedByStaffName { get; set; } = string.Empty;
    public string? CollectedByStaffName { get; set; }
    public DateTime PaymentDate { get; set; }
    public bool OrderFullyPaid { get; set; }
    public decimal RemainingAmount { get; set; }

    // Cash only: amount tendered minus amount applied, calculated by the server. 0 for Card/QR.
    public decimal ChangeDue { get; set; }

    // Takeaway auto-send: how many kitchen tickets this (final) payment created.
    // 0 for partial payments, dine-in orders, or when nothing could be sent.
    public int KitchenTicketsCreated { get; set; }

    // True when the server queued this payment's receipt: the browser must not print it too.
    public bool ReceiptQueued { get; set; }
}

// ---------------------------------------------------------------
// REFUND
// ---------------------------------------------------------------

public class CreateRefundDto
{
    public int PaymentID { get; set; }
    public decimal Amount { get; set; }
    public string? Reason { get; set; }
}

public class RefundDto
{
    public int RefundID { get; set; }
    public int PaymentID { get; set; }
    public decimal Amount { get; set; }
    public string? Reason { get; set; }
    public string ApprovedByStaffName { get; set; } = string.Empty;
    public DateTime RefundDate { get; set; }
}

// ---------------------------------------------------------------
// PAYMENT SUMMARY - per-payment row for the refund picker
// ---------------------------------------------------------------

public class PaymentSummaryDto
{
    public int PaymentID { get; set; }
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateTime PaymentDate { get; set; }
    public string ProcessedByStaffName { get; set; } = string.Empty;
    public decimal TotalRefunded { get; set; }
    public decimal RefundableAmount { get; set; }
}
