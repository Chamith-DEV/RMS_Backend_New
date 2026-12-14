namespace RMS.Domain.DEntities;

public enum KitchenMode
{
    // Kitchen staff use the KDS screen: tickets go New -> Accepted -> Ready.
    Display = 0,

    // No kitchen screen: tickets are printed at the station and stored as Printed.
    PrintOnly = 1
}

// Single-row table (Id = 1). Seeded in RMSDbContext; never inserted at runtime.
public class RestaurantSettings
{
    public const int SingletonId = 1;
    public const string DefaultRestaurantName = "My Restaurant";
    public const string DefaultFormat = "Thermal80mm";

    public int Id { get; set; } = SingletonId;

    public KitchenMode KitchenMode { get; set; } = KitchenMode.Display;

    // Only used in Display mode; PrintOnly always prints.
    public bool AutoPrintKot { get; set; }
    public bool AutoPrintReceipt { get; set; }

    public string RestaurantName { get; set; } = DefaultRestaurantName;

    // Allowed values: Thermal80mm, Thermal58mm, A4.
    public string ReceiptFormat { get; set; } = DefaultFormat;
    public string KotFormat { get; set; } = DefaultFormat;

    // Added to the bill of an order opened from a booking. 0 = off. Copied onto each new booking.
    public decimal ReservationFee { get; set; }

    // Server-side printing. Off = the browser prints through QZ Tray, as before.
    public bool PrintFromServer { get; set; }

    // Windows printer names on the API PC. Used only when PrintFromServer is on or for test prints.
    public string? KitchenPrinterName { get; set; }
    public string? BarPrinterName { get; set; }
    public string? ReceiptPrinterName { get; set; }

    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedByStaffID { get; set; }
}
