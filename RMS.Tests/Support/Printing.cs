using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Tests.Support;

// Records what would have gone to a printer. Results are used in order, then "sent".
public sealed class FakeDispatcher : IPrintDispatcher
{
    public readonly List<(string Printer, string Document)> Sent = new();
    public readonly Queue<PrintSendResult> Results = new();
    public Action? WhileSending;

    public bool IsSupported => true;
    public IReadOnlyList<string> GetPrinters() => new[] { "Kitchen-80", "Bar-58", "Till", "Microsoft Print to PDF" };

    public PrintSendResult Send(string printerName, string documentName, byte[] data)
    {
        Sent.Add((printerName, documentName));
        WhileSending?.Invoke();
        return Results.Count > 0 ? Results.Dequeue() : PrintSendResult.Sent;
    }
}

public sealed class TestActor : IAuditContext
{
    public AuditActor? Actor => new(1, "admin", "Admin");
    public string? ClientIp => null;
}

public sealed class FixedNumbers : IDailyKOTNumberService, IInvoiceNumberService
{
    private int _next;

    public Task<(int dailyKOTNumber, DateOnly businessDate)> GetNextAsync(string station) =>
        Task.FromResult((++_next, new DateOnly(2026, 12, 10)));

    Task<string> IInvoiceNumberService.GetNextAsync() => Task.FromResult($"INV-TEST-{++_next:D4}");
}

// Fails at the very end of a transaction, after everything inside it has run.
public sealed class FailOnCommit : DbTransactionInterceptor
{
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("commit failed");
}

public static class PrintingKit
{
    public static AuditService Audit(RMSDbContext db) =>
        new(db, new TestActor(), null!, NullLogger<AuditService>.Instance);

    public static OrderService Orders(RMSDbContext db) =>
        new(db, null!, new FixedNumbers(), new BillingCalculator(db), TestClock.Colombo(),
            new SettingsService(db, Audit(db)), Audit(db));

    public static CashTenderMemory Tenders() => new(TimeProvider.System);

    public static PaymentService Payments(RMSDbContext db, ICashTenderMemory? tenders = null) =>
        new(db, new FixedNumbers(), new BillingCalculator(db), TestClock.Colombo(), Audit(db),
            tenders ?? Tenders());

    public static PrintJobProcessor Processor(RMSDbContext db, IPrintDispatcher dispatcher, TimeProvider time,
        ICashTenderMemory? tenders = null) =>
        new(db, new KitchenService(db),
            new ReceiptService(db, new BillingCalculator(db), new SettingsService(db, Audit(db))),
            dispatcher, TestClock.Colombo(), time, NullLogger<PrintJobProcessor>.Instance, tenders ?? Tenders());

    public static void Settings(SqliteTestDb sqlite, Action<RestaurantSettings> change)
    {
        using var db = sqlite.Create();
        var settings = db.RestaurantSettings.Single();
        change(settings);
        db.SaveChanges();
    }

    // Server printing on, everything automatic, one printer per target.
    public static void ServerPrintingOn(SqliteTestDb sqlite) => Settings(sqlite, s =>
    {
        s.PrintFromServer = true;
        s.AutoPrintKot = true;
        s.AutoPrintReceipt = true;
        s.KitchenPrinterName = "Kitchen-80";
        s.BarPrinterName = "Bar-58";
        s.ReceiptPrinterName = "Till";
    });

    public static List<PrintJob> Jobs(SqliteTestDb sqlite)
    {
        using var db = sqlite.Create();
        return db.PrintJobs.OrderBy(j => j.PrintJobID).ToList();
    }

    // An order with one item (seeded menu item 1), not yet sent to the kitchen.
    public static int Order(SqliteTestDb sqlite, bool dineIn, DateTime? paidAt = null)
    {
        using var db = sqlite.Create();
        var builder = Seed.Order().Item(1000m);
        if (dineIn) builder.DineIn();
        if (paidAt != null) builder.PaidAt(paidAt.Value);
        return builder.Build(db).OrderID;
    }
}
