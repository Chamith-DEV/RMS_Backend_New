namespace RMS.Application.DTOs;

public class PrinterConfigDto
{
    // False when the API is not running on Windows.
    public bool Supported { get; set; }
    public bool PrintFromServer { get; set; }
    public string? KitchenPrinter { get; set; }
    public string? BarPrinter { get; set; }
    public string? ReceiptPrinter { get; set; }
}

public class UpdatePrinterConfigDto
{
    public string? KitchenPrinter { get; set; }
    public string? BarPrinter { get; set; }
    public string? ReceiptPrinter { get; set; }
}

public class TestPrintRequestDto
{
    // Kitchen, Bar or Receipt.
    public string? Target { get; set; }
    // Admin only: test a printer before saving it. Omitted = the saved printer.
    public string? PrinterName { get; set; }
}

public class PrintJobDto
{
    public int PrintJobID { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IsReprint { get; set; }
    public bool MayBePrinted { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public int? KOTID { get; set; }
    public int? DailyKOTNumber { get; set; }
    public int? PaymentID { get; set; }
    public string? InvoiceNumber { get; set; }
    public int DailyOrderNumber { get; set; }
}

public class ReprintRequestDto
{
    // Kot or Receipt.
    public string? Type { get; set; }
    public int? KOTID { get; set; }
    public int? PaymentID { get; set; }
    // Receipt only: also print cash received and change, if the server still has them.
    public bool IncludeCash { get; set; }
}
