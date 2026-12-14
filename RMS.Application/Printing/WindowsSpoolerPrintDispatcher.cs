using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RMS.Application.Interfaces;

namespace RMS.Application.Printing;

// Sends raw ESC/POS bytes to a printer installed on this PC, through winspool.drv (datatype RAW,
// so the printer driver does not re-render them).
[SupportedOSPlatform("windows")]
public sealed class WindowsSpoolerPrintDispatcher : IPrintDispatcher
{
    public bool IsSupported => true;

    // Printers visible to the account the API runs as.
    public IReadOnlyList<string> GetPrinters()
    {
        const uint localAndConnections = 0x2 | 0x4;
        EnumPrinters(localAndConnections, null, 4, IntPtr.Zero, 0, out var needed, out _);
        if (needed == 0) return Array.Empty<string>();

        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            if (!EnumPrinters(localAndConnections, null, 4, buffer, needed, out _, out var count))
                return Array.Empty<string>();

            var size = Marshal.SizeOf<PrinterInfo4>();
            var names = new List<string>((int)count);
            for (var i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<PrinterInfo4>(buffer + i * size);
                var name = Marshal.PtrToStringUni(info.PrinterName);
                if (!string.IsNullOrEmpty(name)) names.Add(name);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public PrintSendResult Send(string printerName, string documentName, byte[] data)
    {
        if (!OpenPrinter(printerName, out var printer, IntPtr.Zero))
            return PrintSendResult.NotSent($"Cannot open the printer \"{printerName}\". {LastError()}");

        try
        {
            var problem = StatusProblem(printer);
            if (problem != null)
                return PrintSendResult.NotSent($"The printer \"{printerName}\" {problem}.");

            var doc = new DocInfo1 { DocName = documentName, OutputFile = null, DataType = "RAW" };
            if (StartDocPrinter(printer, 1, doc) == 0)
                return PrintSendResult.NotSent($"Windows did not accept the print job. {LastError()}");

            // From here on Windows holds a job. On a failure it is aborted, but part of it may
            // already have reached the printer.
            if (!StartPagePrinter(printer)
                || !WritePrinter(printer, data, data.Length, out var written)
                || written != data.Length)
            {
                var error = LastError();
                AbortPrinter(printer);
                return PrintSendResult.Uncertain($"Sending to the printer failed part way. {error}");
            }

            if (!EndPagePrinter(printer) || !EndDocPrinter(printer))
                return PrintSendResult.Uncertain($"The print job could not be finished. {LastError()}");

            return PrintSendResult.Sent;
        }
        finally { ClosePrinter(printer); }
    }

    // Many USB thermal drivers report little here; this catches the states Windows does know.
    private static string? StatusProblem(IntPtr printer)
    {
        GetPrinter(printer, 2, IntPtr.Zero, 0, out var needed);
        if (needed == 0) return null;

        var buffer = Marshal.AllocHGlobal((int)needed);
        try
        {
            if (!GetPrinter(printer, 2, buffer, needed, out _)) return null;
            var info = Marshal.PtrToStructure<PrinterInfo2>(buffer);

            const uint workOffline = 0x400;
            if ((info.Attributes & workOffline) != 0) return "is set to work offline";
            if ((info.Status & 0x00000001) != 0) return "is paused";
            if ((info.Status & 0x00000080) != 0) return "is offline";
            if ((info.Status & 0x00000010) != 0) return "is out of paper";
            if ((info.Status & 0x00400000) != 0) return "has its cover open";
            if ((info.Status & 0x00000008) != 0) return "has a paper jam";
            if ((info.Status & (0x00000002 | 0x00001000 | 0x00100000)) != 0) return "reports an error";
            return null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static string LastError()
    {
        var code = Marshal.GetLastWin32Error();
        return $"(Windows error {code}: {new Win32Exception(code).Message})";
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class DocInfo1
    {
        public string? DocName;
        public string? OutputFile;
        public string? DataType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PrinterInfo4
    {
        public IntPtr PrinterName;
        public IntPtr ServerName;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PrinterInfo2
    {
        public IntPtr ServerName, PrinterName, ShareName, PortName, DriverName, Comment, Location,
            DevMode, SepFile, PrintProcessor, DataType, Parameters, SecurityDescriptor;
        public uint Attributes, Priority, DefaultPriority, StartTime, UntilTime, Status, Jobs, AveragePpm;
    }

    private const string Spooler = "winspool.drv";

    [DllImport(Spooler, EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string printerName, out IntPtr printer, IntPtr defaults);

    [DllImport(Spooler, SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr printer);

    [DllImport(Spooler, EntryPoint = "StartDocPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int StartDocPrinter(IntPtr printer, int level, [In] DocInfo1 docInfo);

    [DllImport(Spooler, SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr printer);

    [DllImport(Spooler, SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr printer);

    [DllImport(Spooler, SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr printer);

    [DllImport(Spooler, SetLastError = true)]
    private static extern bool WritePrinter(IntPtr printer, byte[] data, int count, out int written);

    [DllImport(Spooler, SetLastError = true)]
    private static extern bool AbortPrinter(IntPtr printer);

    [DllImport(Spooler, EntryPoint = "GetPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetPrinter(IntPtr printer, uint level, IntPtr buffer, uint size, out uint needed);

    [DllImport(Spooler, EntryPoint = "EnumPrintersW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumPrinters(uint flags, string? name, uint level, IntPtr buffer, uint size,
        out uint needed, out uint returned);
}
