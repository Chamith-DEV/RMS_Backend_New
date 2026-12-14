using Microsoft.EntityFrameworkCore;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Printing;

// Adds print jobs to the caller's DbContext, so they are saved (or rolled back) in the same
// transaction as the send, payment or cancellation that caused them.
public static class PrintQueue
{
    public static PrintJob NewJob(PrintJobType type, PrintTarget target, int? staffId, bool isReprint = false)
    {
        var now = DateTime.UtcNow;
        return new PrintJob
        {
            Type = type,
            Target = target,
            Status = PrintJobStatus.Pending,
            IsReprint = isReprint,
            CreatedAt = now,
            QueuedAt = now,
            NextAttemptAt = now,
            RequestedByStaffID = staffId
        };
    }

    // Call before the tickets are saved.
    public static void AddKitchenTickets(RMSDbContext db, RestaurantSettings settings,
        IEnumerable<KitchenTicket> tickets, int staffId)
    {
        if (!settings.PrintFromServer || !PrintRules.AutoPrintKot(settings)) return;

        foreach (var ticket in tickets)
        {
            var job = NewJob(PrintJobType.Kot, PrintRules.TargetFor(ticket.Station), staffId);
            job.KitchenTicket = ticket;
            db.PrintJobs.Add(job);
        }
    }

    // Call before the payment is saved. True when a receipt job was added.
    public static async Task<bool> AddReceiptAsync(RMSDbContext db, Payment payment, int staffId)
    {
        var settings = await db.RestaurantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId);
        if (settings is not { PrintFromServer: true, AutoPrintReceipt: true }) return false;

        var job = NewJob(PrintJobType.Receipt, PrintTarget.Receipt, staffId);
        job.Payment = payment;
        db.PrintJobs.Add(job);
        return true;
    }

    // Call inside the cancellation transaction for the tickets being cancelled. A ticket that
    // certainly never reached a printer is just dropped from the queue; otherwise (printed,
    // printing, maybe on paper, or printed by a browser) the station gets a cancellation slip.
    public static async Task HandleCancelledTicketsAsync(RMSDbContext db,
        IEnumerable<KitchenTicket> tickets, int staffId)
    {
        var settings = await db.RestaurantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId);
        if (settings is not { PrintFromServer: true }) return;

        foreach (var ticket in tickets)
        {
            var kotId = ticket.KOTID;
            var jobs = db.PrintJobs.Where(j => j.KOTID == kotId && j.Type == PrintJobType.Kot);

            // One conditional update, not read-then-write: the worker may be claiming this job.
            var neverSent = await jobs
                .Where(j => !j.IsReprint && j.Status == PrintJobStatus.Pending
                            && j.Attempts == 0 && !j.MayBePrinted)
                .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, PrintJobStatus.Cancelled));

            await jobs
                .Where(j => j.Status == PrintJobStatus.Pending || j.Status == PrintJobStatus.Failed)
                .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, PrintJobStatus.Cancelled));

            if (neverSent == 0 && PrintRules.AutoPrintKot(settings))
            {
                var slip = NewJob(PrintJobType.CancelSlip, PrintRules.TargetFor(ticket.Station), staffId);
                slip.KOTID = kotId;
                db.PrintJobs.Add(slip);
            }
        }
    }

    // Call inside the void transaction, with the tickets the voided item is on.
    public static async Task AddVoidSlipsAsync(RMSDbContext db, int orderItemId,
        IEnumerable<KitchenTicket> tickets, int staffId)
    {
        var settings = await db.RestaurantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == RestaurantSettings.SingletonId);
        if (settings is not { PrintFromServer: true } || !PrintRules.AutoPrintKot(settings)) return;

        foreach (var ticket in tickets.Where(t => t.Status != KotStatus.Cancelled))
        {
            var kotId = ticket.KOTID;

            // A ticket still waiting untouched prints afterwards with the item marked VOID, so it
            // needs no slip. The update changes nothing but locks the row until the void commits,
            // so the worker cannot print the old content in between.
            var waiting = await db.PrintJobs
                .Where(j => j.KOTID == kotId && j.Type == PrintJobType.Kot && !j.IsReprint
                            && j.Status == PrintJobStatus.Pending && j.Attempts == 0 && !j.MayBePrinted)
                .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, PrintJobStatus.Pending));
            if (waiting > 0) continue;

            var slip = NewJob(PrintJobType.VoidSlip, PrintRules.TargetFor(ticket.Station), staffId);
            slip.KOTID = kotId;
            slip.OrderItemID = orderItemId;
            db.PrintJobs.Add(slip);
        }
    }
}
