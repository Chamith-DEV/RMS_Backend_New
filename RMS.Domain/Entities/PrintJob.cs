namespace RMS.Domain.DEntities;

public enum PrintJobType { Kot, CancelSlip, Receipt, VoidSlip }

public enum PrintTarget { Kitchen, Bar, Receipt }

public enum PrintJobStatus
{
    Pending,
    Printing,
    // The Windows spooler accepted the document ("Sent to printer" in the UI).
    Printed,
    Failed,
    // Not needed any more: order cancelled before printing, switch turned off, or dismissed.
    Cancelled
}

// One document for the server to print. Holds references only: the content is built when it prints.
public class PrintJob
{
    public const int ErrorMaxLength = 500;

    public int PrintJobID { get; set; }
    public PrintJobType Type { get; set; }
    public PrintTarget Target { get; set; }

    public int? KOTID { get; set; }
    public KitchenTicket? KitchenTicket { get; set; }

    // VoidSlip only: the voided item on that ticket.
    public int? OrderItemID { get; set; }
    public OrderItem? OrderItem { get; set; }

    public int? PaymentID { get; set; }
    public Payment? Payment { get; set; }

    public bool IsReprint { get; set; }
    public PrintJobStatus Status { get; set; }

    // True once Windows may have accepted the document, so paper may exist.
    public bool MayBePrinted { get; set; }

    public int Attempts { get; set; }
    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; }
    // Set at creation and again on Retry: the age limit counts from here.
    public DateTime QueuedAt { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? ClaimedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int? RequestedByStaffID { get; set; }
}
