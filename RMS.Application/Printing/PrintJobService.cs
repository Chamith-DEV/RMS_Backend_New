using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Printing;

public class PrintJobService : IPrintJobService
{
    private readonly RMSDbContext _db;

    private readonly ICashTenderMemory _tenders;

    public PrintJobService(RMSDbContext db, ICashTenderMemory tenders)
    {
        _db = db;
        _tenders = tenders;
    }

    private async Task<bool> ServerPrintingOnAsync() =>
        await _db.RestaurantSettings.AsNoTracking()
            .AnyAsync(s => s.Id == RestaurantSettings.SingletonId && s.PrintFromServer);

    public async Task<(List<PrintJobDto> jobs, ErrorDto? error)> ListAsync(string? status, int hours)
    {
        var query = _db.PrintJobs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!TryParseName<PrintJobStatus>(status, out var wanted))
                return (new(), Error("INVALID_PARAMETER", "Unknown print job status."));
            query = query.Where(j => j.Status == wanted);
        }

        var since = DateTime.UtcNow.AddHours(-Math.Clamp(hours, 1, 24 * 30));
        return (await ToDtos(query.Where(j => j.CreatedAt >= since)
            .OrderByDescending(j => j.PrintJobID).Take(300)).ToListAsync(), null);
    }

    public async Task<(PrintJobDto? job, ErrorDto? error)> RetryAsync(int printJobId, PrintPermissions allowed)
    {
        var error = await CheckFailedJobAsync(printJobId, allowed);
        if (error != null) return (null, error);
        if (!await ServerPrintingOnAsync()) return (null, Disabled());

        var now = DateTime.UtcNow;
        var rows = await _db.PrintJobs
            .Where(j => j.PrintJobID == printJobId && j.Status == PrintJobStatus.Failed)
            .ExecuteUpdateAsync(u => u
                .SetProperty(j => j.Status, PrintJobStatus.Pending)
                .SetProperty(j => j.Attempts, 0)
                .SetProperty(j => j.LastError, (string?)null)
                .SetProperty(j => j.QueuedAt, now)
                .SetProperty(j => j.NextAttemptAt, now)
                .SetProperty(j => j.CompletedAt, (DateTime?)null));

        return rows == 1 ? (await GetAsync(printJobId), null) : (null, NotFailed());
    }

    public async Task<(PrintJobDto? job, ErrorDto? error)> DismissAsync(int printJobId, PrintPermissions allowed)
    {
        var error = await CheckFailedJobAsync(printJobId, allowed);
        if (error != null) return (null, error);

        var rows = await _db.PrintJobs
            .Where(j => j.PrintJobID == printJobId && j.Status == PrintJobStatus.Failed)
            .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, PrintJobStatus.Cancelled));

        return rows == 1 ? (await GetAsync(printJobId), null) : (null, NotFailed());
    }

    public async Task<(PrintJobDto? job, ErrorDto? error)> ReprintAsync(
        ReprintRequestDto dto, PrintPermissions allowed, int staffId)
    {
        if (!TryParseName<PrintJobType>(dto.Type, out var type) || type is PrintJobType.CancelSlip or PrintJobType.VoidSlip)
            return (null, Error("INVALID_PARAMETER", "type must be Kot or Receipt."));
        if (!MayManage(allowed, type)) return (null, Forbidden());
        if (!await ServerPrintingOnAsync()) return (null, Disabled());

        PrintJob job;
        if (type == PrintJobType.Receipt)
        {
            var exists = await _db.Payments.AnyAsync(p => p.PaymentID == dto.PaymentID
                && (p.PaymentStatus == PaymentStatus.Completed || p.PaymentStatus == PaymentStatus.Refunded));
            if (!exists) return (null, Error("NOT_FOUND", "Payment not found."));

            job = PrintQueue.NewJob(type, PrintTarget.Receipt, staffId, isReprint: true);
            job.PaymentID = dto.PaymentID;
        }
        else
        {
            var ticket = await _db.KitchenTickets.AsNoTracking()
                .Where(t => t.KOTID == dto.KOTID).Select(t => new { t.Station }).FirstOrDefaultAsync();
            if (ticket == null) return (null, Error("NOT_FOUND", "Kitchen ticket not found."));

            // A ticket the server never had a job for (auto-print off) gets its first print here:
            // no "REPRINT" banner, and it counts as the ticket's own job if the order is cancelled.
            var hasFirstPrint = await _db.PrintJobs.AnyAsync(j =>
                j.KOTID == dto.KOTID && j.Type == PrintJobType.Kot && !j.IsReprint);

            job = PrintQueue.NewJob(type, PrintRules.TargetFor(ticket.Station), staffId, isReprint: hasFirstPrint);
            job.KOTID = dto.KOTID;
        }

        // Saved and marked in one transaction, so the worker cannot print it before it is marked.
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            _db.PrintJobs.Add(job);
            await _db.SaveChangesAsync();
            if (type == PrintJobType.Receipt && dto.IncludeCash) _tenders.IncludeInJob(job.PrintJobID);
            await tx.CommitAsync();
        }

        return (await GetAsync(job.PrintJobID), null);
    }

    public async Task<ErrorDto?> BrowserClaimBlockAsync(
        int kotId, PrintClaimKind kind, bool manual, int orderItemId = 0)
    {
        var type = kind switch
        {
            PrintClaimKind.Kot => PrintJobType.Kot,
            PrintClaimKind.Void => PrintJobType.VoidSlip,
            _ => PrintJobType.CancelSlip
        };
        int? itemId = kind == PrintClaimKind.Void ? orderItemId : null;

        if (await OnPaper(_db.PrintJobs.Where(j => j.KOTID == kotId && j.Type == type && j.OrderItemID == itemId))
                .AnyAsync())
            return Error("PRINT_ALREADY_DONE", "The server has already printed this ticket.");

        if (!manual && await ServerPrintingOnAsync())
            return Error("SERVER_PRINTING_ENABLED", "The server prints tickets. Reload this page.");

        return null;
    }

    public async Task<List<PrintClaimDto>> ServerPrintedClaimsAsync()
    {
        var since = DateTime.UtcNow.AddHours(-12);
        var rows = await OnPaper(_db.PrintJobs.AsNoTracking()
                .Where(j => j.KOTID != null && j.CreatedAt >= since))
            .Select(j => new { KOTID = j.KOTID!.Value, j.Type, j.OrderItemID })
            .Distinct()
            .ToListAsync();

        return rows.Select(r => new PrintClaimDto
        {
            KOTID = r.KOTID,
            Kind = (r.Type switch
            {
                PrintJobType.CancelSlip => PrintClaimKind.Cancel,
                PrintJobType.VoidSlip => PrintClaimKind.Void,
                _ => PrintClaimKind.Kot
            }).ToString(),
            OrderItemID = r.OrderItemID ?? 0,
            State = "Printed"
        }).ToList();
    }

    // Jobs that did, or may have, put something on paper. Jobs that failed before Windows
    // accepted them stay printable by a browser: that is what the fallback is for.
    private static IQueryable<PrintJob> OnPaper(IQueryable<PrintJob> jobs) =>
        jobs.Where(j => j.MayBePrinted || j.Status == PrintJobStatus.Printed || j.Status == PrintJobStatus.Printing);

    private async Task<ErrorDto?> CheckFailedJobAsync(int printJobId, PrintPermissions allowed)
    {
        var job = await _db.PrintJobs.AsNoTracking()
            .Where(j => j.PrintJobID == printJobId).Select(j => new { j.Type, j.Status }).FirstOrDefaultAsync();
        if (job == null) return Error("NOT_FOUND", "Print job not found.");
        if (!MayManage(allowed, job.Type)) return Forbidden();
        return job.Status == PrintJobStatus.Failed ? null : NotFailed();
    }

    private Task<PrintJobDto> GetAsync(int printJobId) =>
        ToDtos(_db.PrintJobs.AsNoTracking().Where(j => j.PrintJobID == printJobId)).FirstAsync();

    private static IQueryable<PrintJobDto> ToDtos(IQueryable<PrintJob> jobs) => jobs.Select(j => new PrintJobDto
    {
        PrintJobID = j.PrintJobID,
        Type = j.Type.ToString(),
        Target = j.Target.ToString(),
        Status = j.Status.ToString(),
        IsReprint = j.IsReprint,
        MayBePrinted = j.MayBePrinted,
        Attempts = j.Attempts,
        Error = j.LastError,
        CreatedAt = j.CreatedAt,
        CompletedAt = j.CompletedAt,
        KOTID = j.KOTID,
        DailyKOTNumber = j.KitchenTicket != null ? j.KitchenTicket.DailyKOTNumber : (int?)null,
        PaymentID = j.PaymentID,
        InvoiceNumber = j.Payment != null ? j.Payment.Order.InvoiceNumber : null,
        DailyOrderNumber = j.KitchenTicket != null ? j.KitchenTicket.Order.DailyOrderNumber
            : j.Payment != null ? j.Payment.Order.DailyOrderNumber : 0
    });

    private static bool MayManage(PrintPermissions allowed, PrintJobType type) =>
        type == PrintJobType.Receipt ? allowed.Receipts : allowed.Kitchen;

    // Names only: Enum.TryParse alone would also accept numbers.
    private static bool TryParseName<T>(string? value, out T result) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out result)
        && Enum.GetNames<T>().Any(n => n.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static ErrorDto Error(string code, string message) => new() { Code = code, Message = message };
    private static ErrorDto Disabled() => Error("SERVER_PRINTING_DISABLED", "Server printing is turned off.");
    private static ErrorDto NotFailed() => Error("PRINT_JOB_NOT_FAILED", "Only a failed job can be retried or dismissed.");
    private static ErrorDto Forbidden() => Error("FORBIDDEN", "Your role cannot manage this print job.");
}
