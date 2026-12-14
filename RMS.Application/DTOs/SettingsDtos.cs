namespace RMS.Application.DTOs;

public class SettingsDto
{
    public string KitchenMode { get; set; } = string.Empty;
    public bool AutoPrintKot { get; set; }
    public bool AutoPrintReceipt { get; set; }
    public string RestaurantName { get; set; } = string.Empty;
    public string ReceiptFormat { get; set; } = string.Empty;
    public string KotFormat { get; set; } = string.Empty;
    public bool PrintFromServer { get; set; }
    public decimal ReservationFee { get; set; }
}

// Same JSON shape as SettingsDto. Strings are nullable so a missing field reaches the
// service validation (ErrorDto VALIDATION_ERROR) instead of the automatic model-state 400.
public class UpdateSettingsDto
{
    public string? KitchenMode { get; set; }
    public bool AutoPrintKot { get; set; }
    public bool AutoPrintReceipt { get; set; }
    public string? RestaurantName { get; set; }
    public string? ReceiptFormat { get; set; }
    public string? KotFormat { get; set; }
    // Omitted (an older client) = leave the switch as it is.
    public bool? PrintFromServer { get; set; }
    // Omitted = leave the fee as it is.
    public decimal? ReservationFee { get; set; }
}
