using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Printing;

public sealed record DueJob(string Lane, int PrintJobID);

public sealed record PrintJobChange(int PrintJobID, string Type, string Status);

// Everything the worker does with the queue. Printing is "at most once" automatically: after
// Windows may have accepted a document, only a person (Retry / Reprint) sends it again.
public class PrintJobProcessor
{
    // Delay before retry 1, 2 and 3. After that the job is Failed.
    public static readonly TimeSpan[] RetryDelays =
        { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2) };

    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);

    public const string InterruptedMessage =
        "Printing was interrupted. Check the printer before pressing Retry.";
    public const string TooOldMessage =
        "This job is more than 30 minutes old. Press Retry if it is still needed.";

    private readonly RMSDbContext _db;
    private readonly IKitchenService _kitchen;
    private readonly IReceiptService _receipts;
    private readonly IPrintDispatcher _dispatcher;
    private readonly IBusinessClock _clock;
    private readonly TimeProvider _time;
    private readonly ILogger<PrintJobProcessor> _logger;
    private readonly ICashTenderMemory _tenders;

    public PrintJobProcessor(RMSDbContext db, IKitchenService kitchen, IReceiptService receipts,
        IPrintDispatcher dispatcher, IBusinessClock clock, TimeProvider time, ILogger<PrintJobProcessor> logger,
        ICashTenderMemory tenders)
    {
        _tenders = tenders;
        _db = db;
        _kitchen = kitchen;
        _receipts = receipts;
        _dispatcher = dispatcher;
        _clock = clock;
        _time = time;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private Task<RestaurantSettings?> SettingsAsync() =>
        _db.RestaurantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId);

    // A job left in Printing (the API stopped mid-print) is never sent again by itself.
    // claimedBefore protects jobs claimed just now; "running" are the ones still being sent.
    public async Task<int> FailInterruptedAsync(DateTime claimedBefore, IReadOnlyCollection<int> running)
    {
        var ids = running.ToList();
        var now = Now;
        return await _db.PrintJobs
            .Where(j => j.Status == PrintJobStatus.Printing && j.ClaimedAt <= claimedBefore
                        && !ids.Contains(j.PrintJobID))
            .ExecuteUpdateAsync(u => u
                .SetProperty(j => j.Status, PrintJobStatus.Failed)
                .SetProperty(j => j.MayBePrinted, true)
                .SetProperty(j => j.LastError, InterruptedMessage)
                .SetProperty(j => j.CompletedAt, now));
    }

    // The next job of each printer that may be sent now: one at a time per printer, oldest first.
    // A job waiting for a retry holds its printer's queue, so documents stay in order.
    public async Task<List<DueJob>> GetDueAsync()
    {
        var open = await _db.PrintJobs.AsNoTracking()
            .Where(j => j.Status == PrintJobStatus.Pending || j.Status == PrintJobStatus.Printing)
            .OrderBy(j => j.PrintJobID)
            .Select(j => new { j.PrintJobID, j.Target, j.Status, j.NextAttemptAt })
            .ToListAsync();
        if (open.Count == 0) return new();

        var now = Now;
        var settings = await SettingsAsync();
        if (settings is not { PrintFromServer: true })
        {
            await _db.PrintJobs.Where(j => j.Status == PrintJobStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(j => j.Status, PrintJobStatus.Cancelled)
                    .SetProperty(j => j.LastError, "Server printing was turned off.")
                    .SetProperty(j => j.CompletedAt, now));
            return new();
        }

        // Lanes follow the physical printer: Kitchen and Bar may share one.
        return open
            .GroupBy(j => PrintRules.PrinterFor(settings, j.Target)?.ToUpperInvariant() ?? $"(none){j.Target}")
            .Where(lane => lane.All(j => j.Status == PrintJobStatus.Pending) && lane.First().NextAttemptAt <= now)
            .Select(lane => new DueJob(lane.Key, lane.First().PrintJobID))
            .ToList();
    }

    // Claims and prints one job. Null when another caller claimed it first.
    public async Task<PrintJobChange?> ProcessAsync(int printJobId)
    {
        var now = Now;
        var claimed = await _db.PrintJobs
            .Where(j => j.PrintJobID == printJobId && j.Status == PrintJobStatus.Pending && j.NextAttemptAt <= now)
            .ExecuteUpdateAsync(u => u
                .SetProperty(j => j.Status, PrintJobStatus.Printing)
                .SetProperty(j => j.ClaimedAt, now)
                .SetProperty(j => j.Attempts, j => j.Attempts + 1));
        if (claimed != 1) return null;

        _db.ChangeTracker.Clear();
        var job = await _db.PrintJobs.FirstAsync(j => j.PrintJobID == printJobId);
        var printer = "";

        try
        {
            if (now - job.QueuedAt > MaxAge) return await FinishAsync(job, PrintJobStatus.Failed, TooOldMessage);

            var settings = await SettingsAsync() ?? new RestaurantSettings();
            printer = PrintRules.PrinterFor(settings, job.Target) ?? "";
            if (printer.Length == 0)
                return await FinishAsync(job, PrintJobStatus.Failed,
                    $"No {job.Target} printer is set up. Choose one in Settings.");

            var format = job.Type == PrintJobType.Receipt ? settings.ReceiptFormat : settings.KotFormat;
            if (format == "A4")
                return await FinishAsync(job, PrintJobStatus.Failed,
                    "Server printing supports 80 mm and 58 mm paper only.");

            var width = EscPosRenderer.LineWidthFor(format);
            byte[] data;
            string documentName;

            if (job.Type == PrintJobType.Receipt)
            {
                var (receipt, _) = await _receipts.GetReceiptAsync(job.PaymentID ?? 0);
                if (receipt == null)
                    return await FinishAsync(job, PrintJobStatus.Failed, "The receipt could not be prepared.");

                // Change lines: the payment's own job (and its Retry), or a reprint that asked for
                // them. Not remembered any more = a normal receipt.
                if ((!job.IsReprint || _tenders.IsIncludedInJob(job.PrintJobID))
                    && _tenders.Find(receipt.ReceiptID) is { } tender)
                {
                    receipt.CashReceived = tender.CashReceived;
                    receipt.ChangeDue = tender.ChangeDue;
                }

                data = EscPosRenderer.Receipt(receipt, width, _clock.ToLocal);
                documentName = string.IsNullOrWhiteSpace(receipt.InvoiceNumber)
                    ? $"Receipt-{job.PaymentID}" : receipt.InvoiceNumber;
            }
            else
            {
                var ticket = await _kitchen.GetTicketAsync(job.KOTID ?? 0);
                if (ticket == null)
                    return await FinishAsync(job, PrintJobStatus.Failed, "Kitchen ticket not found.");

                if (job.Type == PrintJobType.Kot && ticket.Status == nameof(KotStatus.Cancelled))
                    return await FinishAsync(job, PrintJobStatus.Cancelled, "The ticket was cancelled.");

                if (job.Type == PrintJobType.VoidSlip)
                {
                    var voided = ticket.Items.FirstOrDefault(i => i.OrderItemID == job.OrderItemID);
                    if (voided == null)
                        return await FinishAsync(job, PrintJobStatus.Failed, "Voided item not found on the ticket.");

                    data = EscPosRenderer.VoidSlip(ticket, voided, width, settings.RestaurantName, _clock.ToLocal);
                    documentName = $"VOID KOT {ticket.DailyKOTNumber}";
                }
                else
                {
                    data = job.Type == PrintJobType.Kot
                        ? EscPosRenderer.KitchenTicket(ticket, width, settings.RestaurantName, job.IsReprint, _clock.ToLocal)
                        : EscPosRenderer.CancelledSlip(ticket, width, settings.RestaurantName, _clock.ToLocal);
                    documentName = job.Type == PrintJobType.Kot
                        ? $"KOT-{ticket.DailyKOTNumber}-{ticket.Station}"
                        : $"CANCELLED KOT {ticket.DailyKOTNumber}";
                }
            }

            var result = _dispatcher.Send(printer, documentName, data);

            if (result.Success)
            {
                job.MayBePrinted = true;
                return await FinishAsync(job, PrintJobStatus.Printed, null);
            }

            // Windows error text only: never the document or the request.
            _logger.LogWarning("Print job {JobId} ({Type}) on \"{Printer}\" failed: {Error}",
                job.PrintJobID, job.Type, printer, result.Error);

            if (result.Accepted)
            {
                job.MayBePrinted = true;
                return await FinishAsync(job, PrintJobStatus.Failed,
                    $"{result.Error} Check the printer before pressing Retry.");
            }

            return await RetryOrFailAsync(job, result.Error ?? "The printer did not respond.");
        }
        catch (Exception ex)
        {
            // The exception type only: messages can carry data.
            _logger.LogError("Print job {JobId} ({Type}) on \"{Printer}\" threw {Exception}",
                job.PrintJobID, job.Type, printer, ex.GetType().Name);
            return await RetryOrFailAsync(job, "The document could not be prepared or sent.");
        }
    }

    public Task<int> DeleteOldAsync()
    {
        var cutoff = Now - KeepFor;
        return _db.PrintJobs
            .Where(j => j.CreatedAt < cutoff
                        && j.Status != PrintJobStatus.Pending && j.Status != PrintJobStatus.Printing)
            .ExecuteDeleteAsync();
    }

    private Task<PrintJobChange> RetryOrFailAsync(PrintJob job, string error)
    {
        if (job.Attempts > RetryDelays.Length)
            return FinishAsync(job, PrintJobStatus.Failed, error);

        job.NextAttemptAt = Now + RetryDelays[job.Attempts - 1];
        return FinishAsync(job, PrintJobStatus.Pending, error);
    }

    private async Task<PrintJobChange> FinishAsync(PrintJob job, PrintJobStatus status, string? error)
    {
        job.Status = status;
        job.LastError = error is { Length: > PrintJob.ErrorMaxLength } ? error[..PrintJob.ErrorMaxLength] : error;
        job.CompletedAt = status == PrintJobStatus.Pending ? null : Now;
        await _db.SaveChangesAsync();
        return new PrintJobChange(job.PrintJobID, job.Type.ToString(), job.Status.ToString());
    }
}
