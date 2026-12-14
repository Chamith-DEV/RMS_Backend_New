using Microsoft.Extensions.Logging;
using RMS.Application.Interfaces;

namespace RMS.Application.Printing;

// Used on anything that is not Windows: jobs fail with a clear message and nothing crashes.
public sealed class UnsupportedPrintDispatcher : IPrintDispatcher
{
    private const string Message = "Server printing needs the API to run on Windows.";

    private readonly ILogger<UnsupportedPrintDispatcher> _logger;
    private bool _warned;

    public UnsupportedPrintDispatcher(ILogger<UnsupportedPrintDispatcher> logger) => _logger = logger;

    public bool IsSupported => false;

    public IReadOnlyList<string> GetPrinters()
    {
        Warn();
        return Array.Empty<string>();
    }

    public PrintSendResult Send(string printerName, string documentName, byte[] data)
    {
        Warn();
        return PrintSendResult.NotSent(Message);
    }

    private void Warn()
    {
        if (_warned) return;
        _warned = true;
        _logger.LogWarning(Message);
    }
}
