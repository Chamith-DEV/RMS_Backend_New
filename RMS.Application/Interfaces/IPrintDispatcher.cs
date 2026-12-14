namespace RMS.Application.Interfaces;

// Accepted = the operating system may now hold the document, so a retry could print it twice.
public sealed record PrintSendResult(bool Success, bool Accepted, string? Error)
{
    public static readonly PrintSendResult Sent = new(true, true, null);
    public static PrintSendResult NotSent(string error) => new(false, false, error);
    public static PrintSendResult Uncertain(string error) => new(false, true, error);
}

// How bytes reach a printer. Only the local Windows spooler is implemented; a hosted API would
// add another dispatcher and keep the queue and renderer.
public interface IPrintDispatcher
{
    bool IsSupported { get; }
    IReadOnlyList<string> GetPrinters();
    PrintSendResult Send(string printerName, string documentName, byte[] data);
}
