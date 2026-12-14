using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IPrinterConfigService
{
    IReadOnlyList<string> GetInstalledPrinters();
    Task<PrinterConfigDto> GetAsync();

    // Errors: PRINTER_NOT_FOUND, PRINTER_NOT_SUPPORTED.
    Task<(PrinterConfigDto? config, ErrorDto? error)> UpdateAsync(UpdatePrinterConfigDto dto, int staffId);

    // Prints at once, not through the queue, so the result can be shown immediately.
    // Errors: INVALID_PARAMETER, PRINTER_NOT_CONFIGURED, PRINTER_NOT_FOUND, PRINTER_NOT_SUPPORTED,
    // SERVER_PRINT_FORMAT_UNSUPPORTED, PRINT_FAILED.
    Task<ErrorDto?> TestPrintAsync(string? target, string? printerName);
}
