using System.Text.RegularExpressions;
using RMS.Domain.DEntities;

namespace RMS.Application.Printing;

public static class PrintRules
{
    // The same rule the browser uses.
    public static bool AutoPrintKot(RestaurantSettings s) =>
        s.KitchenMode == KitchenMode.PrintOnly || s.AutoPrintKot;

    // Virtual "printers" write a file: they cannot read ESC/POS bytes.
    public static bool IsVirtualPrinter(string name) =>
        Regex.IsMatch(name, "pdf|xps|onenote", RegexOptions.IgnoreCase);

    public static PrintTarget TargetFor(Station station) =>
        station == Station.Bar ? PrintTarget.Bar : PrintTarget.Kitchen;

    public static string? PrinterFor(RestaurantSettings s, PrintTarget target) => target switch
    {
        PrintTarget.Kitchen => s.KitchenPrinterName,
        PrintTarget.Bar => s.BarPrinterName,
        _ => s.ReceiptPrinterName
    };
}
