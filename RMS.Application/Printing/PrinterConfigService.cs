using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Printing;

public class PrinterConfigService : IPrinterConfigService
{
    private readonly RMSDbContext _db;
    private readonly IPrintDispatcher _dispatcher;
    private readonly IAuditService _audit;

    public PrinterConfigService(RMSDbContext db, IPrintDispatcher dispatcher, IAuditService audit)
    {
        _db = db;
        _dispatcher = dispatcher;
        _audit = audit;
    }

    public IReadOnlyList<string> GetInstalledPrinters() =>
        _dispatcher.GetPrinters().Where(p => !PrintRules.IsVirtualPrinter(p)).ToList();

    public async Task<PrinterConfigDto> GetAsync() => ToDto(await CurrentAsync());

    public async Task<(PrinterConfigDto? config, ErrorDto? error)> UpdateAsync(
        UpdatePrinterConfigDto dto, int staffId)
    {
        var kitchen = Clean(dto.KitchenPrinter);
        var bar = Clean(dto.BarPrinter);
        var receipt = Clean(dto.ReceiptPrinter);

        var settings = await _db.RestaurantSettings.FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId);
        if (settings == null)
        {
            settings = new RestaurantSettings { Id = RestaurantSettings.SingletonId };
            _db.RestaurantSettings.Add(settings);
        }

        // A name that is already saved is kept even if the printer is missing right now.
        var installed = _dispatcher.GetPrinters();
        foreach (var (name, saved) in new[]
                 {
                     (kitchen, settings.KitchenPrinterName), (bar, settings.BarPrinterName),
                     (receipt, settings.ReceiptPrinterName)
                 })
        {
            if (name == null || name == saved) continue;
            var error = CheckPrinter(name, installed);
            if (error != null) return (null, error);
        }

        var changes = new Dictionary<string, object?>();
        void Diff(string key, string? before, string? after)
        {
            if (before != after) changes[key] = new { before, after };
        }
        Diff("kitchenPrinter", settings.KitchenPrinterName, kitchen);
        Diff("barPrinter", settings.BarPrinterName, bar);
        Diff("receiptPrinter", settings.ReceiptPrinterName, receipt);

        if (changes.Count > 0)
        {
            _audit.Record(new AuditEntry(AuditActions.SettingsChanged, "RestaurantSettings",
                RestaurantSettings.SingletonId, $"Server printers changed: {string.Join(", ", changes.Keys)}")
            {
                Details = changes
            });
            settings.KitchenPrinterName = kitchen;
            settings.BarPrinterName = bar;
            settings.ReceiptPrinterName = receipt;
            settings.UpdatedAt = DateTime.UtcNow;
            settings.UpdatedByStaffID = staffId;
            await _db.SaveChangesAsync();
        }

        return (ToDto(settings), null);
    }

    public async Task<ErrorDto?> TestPrintAsync(string? target, string? printerName)
    {
        var wanted = Enum.GetNames<PrintTarget>()
            .FirstOrDefault(n => n.Equals(target, StringComparison.OrdinalIgnoreCase));
        if (wanted == null) return Error("INVALID_PARAMETER", "target must be Kitchen, Bar or Receipt.");

        var kind = Enum.Parse<PrintTarget>(wanted);
        var settings = await CurrentAsync();
        var printer = Clean(printerName) ?? PrintRules.PrinterFor(settings, kind);
        if (printer == null) return Error("PRINTER_NOT_CONFIGURED", $"No {kind} printer is set up.");

        var error = CheckPrinter(printer, _dispatcher.GetPrinters());
        if (error != null) return error;

        var format = kind == PrintTarget.Receipt ? settings.ReceiptFormat : settings.KotFormat;
        if (format == "A4")
            return Error("SERVER_PRINT_FORMAT_UNSUPPORTED", "Server printing supports 80 mm and 58 mm paper only.");

        var page = EscPosRenderer.TestPage(kind.ToString(), printer, format);
        var result = await Task.Run(() => _dispatcher.Send(printer, $"RMS Test Print ({kind})", page));

        return result.Success ? null : Error("PRINT_FAILED", result.Error ?? "The printer did not respond.");
    }

    private ErrorDto? CheckPrinter(string name, IReadOnlyList<string> installed)
    {
        if (!_dispatcher.IsSupported)
            return Error("PRINTER_NOT_SUPPORTED", "Server printing needs the API to run on Windows.");
        if (!installed.Contains(name, StringComparer.OrdinalIgnoreCase))
            return Error("PRINTER_NOT_FOUND", $"The printer \"{name}\" is not installed on the server.");
        if (PrintRules.IsVirtualPrinter(name))
            return Error("PRINTER_NOT_SUPPORTED", "PDF and other virtual printers cannot be used for server printing.");
        return null;
    }

    private async Task<RestaurantSettings> CurrentAsync() =>
        await _db.RestaurantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId)
        ?? new RestaurantSettings();

    private PrinterConfigDto ToDto(RestaurantSettings s) => new()
    {
        Supported = _dispatcher.IsSupported,
        PrintFromServer = s.PrintFromServer,
        KitchenPrinter = s.KitchenPrinterName,
        BarPrinter = s.BarPrinterName,
        ReceiptPrinter = s.ReceiptPrinterName
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ErrorDto Error(string code, string message) => new() { Code = code, Message = message };
}
