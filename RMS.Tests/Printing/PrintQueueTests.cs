using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Printing;

// The queue itself: claiming, order per printer, retries, failures and the browser guard.
public class PrintQueueTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();
    private readonly FakeDispatcher _printer = new();
    private readonly FakeTime _time = new(DateTime.UtcNow);

    private static readonly PrintPermissions All = new(Receipts: true, Kitchen: true);

    public PrintQueueTests() => PrintingKit.ServerPrintingOn(_sqlite);

    public void Dispose() => _sqlite.Dispose();

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // A sent ticket with one pending job, as send-to-kitchen leaves it.
    private (int jobId, int kotId) Ticket(Station station = Station.Kitchen)
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: true);
        using var db = _sqlite.Create();
        var ticket = new KitchenTicket { OrderID = orderId, Station = station, SentAt = Now, DailyKOTNumber = 1 };
        var job = PrintQueue.NewJob(PrintJobType.Kot, PrintRules.TargetFor(station), 3);
        job.CreatedAt = job.QueuedAt = job.NextAttemptAt = Now;
        job.KitchenTicket = ticket;
        db.PrintJobs.Add(job);
        db.SaveChanges();
        return (job.PrintJobID, ticket.KOTID);
    }

    private async Task<PrintJobChange?> ProcessAsync(int jobId)
    {
        using var db = _sqlite.Create();
        return await PrintingKit.Processor(db, _printer, _time).ProcessAsync(jobId);
    }

    private async Task<List<int>> DueAsync()
    {
        using var db = _sqlite.Create();
        return (await PrintingKit.Processor(db, _printer, _time).GetDueAsync()).Select(d => d.PrintJobID).ToList();
    }

    private PrintJob Job(int id) => PrintingKit.Jobs(_sqlite).Single(j => j.PrintJobID == id);

    private async Task<T> Service<T>(Func<PrintJobService, Task<T>> call)
    {
        using var db = _sqlite.Create();
        return await call(new PrintJobService(db, PrintingKit.Tenders()));
    }

    // ---------------- claim and order ----------------

    [Fact]
    public async Task A_job_being_printed_cannot_be_claimed_again()
    {
        var (jobId, _) = Ticket();
        PrintJobChange? second = null;
        List<int>? dueMeanwhile = null;
        _printer.WhileSending = () =>
        {
            _printer.WhileSending = null;
            second = ProcessAsync(jobId).GetAwaiter().GetResult();
            dueMeanwhile = DueAsync().GetAwaiter().GetResult();
        };

        var first = await ProcessAsync(jobId);

        Assert.Equal("Printed", first!.Status);
        Assert.Null(second);
        Assert.Empty(dueMeanwhile!);
        Assert.Single(_printer.Sent);
        Assert.Null(await ProcessAsync(jobId));   // nor afterwards
    }

    [Fact]
    public async Task One_job_at_a_time_per_printer_oldest_first()
    {
        var (first, _) = Ticket();
        var (second, _) = Ticket();
        var (bar, _) = Ticket(Station.Bar);

        Assert.Equal(new[] { first, bar }, (await DueAsync()).Order());

        await ProcessAsync(first);
        Assert.Equal(new[] { second, bar }, (await DueAsync()).Order());
    }

    [Fact]
    public async Task Two_targets_on_one_printer_share_its_queue()
    {
        PrintingKit.Settings(_sqlite, s => s.BarPrinterName = "KITCHEN-80");
        var (kitchen, _) = Ticket();
        Ticket(Station.Bar);

        Assert.Equal(new[] { kitchen }, await DueAsync());
    }

    // ---------------- retry and failure ----------------

    [Fact]
    public async Task A_job_Windows_did_not_accept_is_retried_three_times_then_fails()
    {
        var (jobId, _) = Ticket();
        var (later, _) = Ticket();
        for (var i = 0; i < 4; i++) _printer.Results.Enqueue(PrintSendResult.NotSent("The printer is offline."));

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            Assert.Equal("Pending", (await ProcessAsync(jobId))!.Status);
            var waiting = Job(jobId);
            Assert.Equal(attempt, waiting.Attempts);
            Assert.Equal(Now + PrintJobProcessor.RetryDelays[attempt - 1], waiting.NextAttemptAt);

            // The waiting job holds its printer: the later one may not overtake it.
            Assert.Empty(await DueAsync());
            Assert.Null(await ProcessAsync(jobId));
            _time.Advance(PrintJobProcessor.RetryDelays[attempt - 1]);
        }

        Assert.Equal("Failed", (await ProcessAsync(jobId))!.Status);
        var failed = Job(jobId);
        Assert.Equal((4, false, "The printer is offline."), (failed.Attempts, failed.MayBePrinted, failed.LastError));
        Assert.Equal(new[] { later }, await DueAsync());
    }

    [Fact]
    public async Task A_failure_after_Windows_accepted_the_job_is_not_retried()
    {
        var (jobId, _) = Ticket();
        _printer.Results.Enqueue(PrintSendResult.Uncertain("Sending failed part way."));

        Assert.Equal("Failed", (await ProcessAsync(jobId))!.Status);

        Assert.True(Job(jobId).MayBePrinted);
        Assert.Empty(await DueAsync());
    }

    [Fact]
    public async Task An_interrupted_job_is_marked_failed_and_never_sent_by_itself()
    {
        var (jobId, _) = Ticket();
        using (var db = _sqlite.Create())
        {
            var job = db.PrintJobs.Single();
            job.Status = PrintJobStatus.Printing;
            job.ClaimedAt = Now.AddMinutes(-5);
            db.SaveChanges();
        }

        using (var db = _sqlite.Create())
            Assert.Equal(1, await PrintingKit.Processor(db, _printer, _time).FailInterruptedAsync(Now, Array.Empty<int>()));

        var failed = Job(jobId);
        Assert.Equal((PrintJobStatus.Failed, true), (failed.Status, failed.MayBePrinted));
        Assert.Empty(await DueAsync());
        Assert.Empty(_printer.Sent);
    }

    [Fact]
    public async Task An_old_job_fails_instead_of_printing()
    {
        var (jobId, _) = Ticket();
        _time.Advance(PrintJobProcessor.MaxAge + TimeSpan.FromSeconds(1));

        Assert.Equal("Failed", (await ProcessAsync(jobId))!.Status);
        Assert.Empty(_printer.Sent);
    }

    [Fact]
    public async Task A_missing_printer_fails_at_once_with_a_readable_error()
    {
        PrintingKit.Settings(_sqlite, s => s.KitchenPrinterName = null);
        var (jobId, _) = Ticket();

        await ProcessAsync(jobId);

        var job = Job(jobId);
        Assert.Equal(PrintJobStatus.Failed, job.Status);
        Assert.Contains("No Kitchen printer", job.LastError);
    }

    [Fact]
    public async Task Turning_the_switch_off_drops_waiting_jobs()
    {
        var (jobId, _) = Ticket();
        PrintingKit.Settings(_sqlite, s => s.PrintFromServer = false);

        Assert.Empty(await DueAsync());
        Assert.Equal(PrintJobStatus.Cancelled, Job(jobId).Status);
    }

    // ---------------- retry, dismiss, reprint ----------------

    [Fact]
    public async Task Retry_puts_a_failed_job_back_and_it_prints()
    {
        var (jobId, _) = Ticket();
        _printer.Results.Enqueue(PrintSendResult.Uncertain("x"));
        await ProcessAsync(jobId);

        var (job, error) = await Service(s => s.RetryAsync(jobId, All));

        Assert.Null(error);
        Assert.Equal(("Pending", 0), (job!.Status, job.Attempts));
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal("Printed", (await ProcessAsync(jobId))!.Status);
    }

    [Fact]
    public async Task Retry_and_dismiss_are_for_failed_jobs_and_the_right_role()
    {
        var (jobId, _) = Ticket();

        Assert.Equal("PRINT_JOB_NOT_FAILED", (await Service(s => s.RetryAsync(jobId, All))).error!.Code);

        _printer.Results.Enqueue(PrintSendResult.Uncertain("x"));
        await ProcessAsync(jobId);
        var cashier = new PrintPermissions(Receipts: true, Kitchen: false);
        Assert.Equal("FORBIDDEN", (await Service(s => s.RetryAsync(jobId, cashier))).error!.Code);
        Assert.Equal("Cancelled", (await Service(s => s.DismissAsync(jobId, All))).job!.Status);
    }

    [Fact]
    public async Task Reprint_adds_a_new_job_and_needs_server_printing()
    {
        var (_, kotId) = Ticket();
        var request = new ReprintRequestDto { Type = "Kot", KOTID = kotId };

        var (job, error) = await Service(s => s.ReprintAsync(request, All, 1));

        Assert.Null(error);
        Assert.True(job!.IsReprint);
        Assert.Equal(2, PrintingKit.Jobs(_sqlite).Count);

        PrintingKit.Settings(_sqlite, s => s.PrintFromServer = false);
        Assert.Equal("SERVER_PRINTING_DISABLED", (await Service(s => s.ReprintAsync(request, All, 1))).error!.Code);
    }

    [Fact]
    public async Task The_first_manual_print_of_a_ticket_is_not_marked_as_a_reprint()
    {
        var (_, kotId) = Ticket();
        using (var db = _sqlite.Create())
        {
            db.PrintJobs.RemoveRange(db.PrintJobs);   // sent while automatic printing was off
            db.SaveChanges();
        }
        var request = new ReprintRequestDto { Type = "Kot", KOTID = kotId };

        var first = (await Service(s => s.ReprintAsync(request, All, 1))).job!;
        var second = (await Service(s => s.ReprintAsync(request, All, 1))).job!;

        Assert.False(first.IsReprint);
        Assert.True(second.IsReprint);
    }

    // ---------------- the browser fallback ----------------

    private async Task<string?> BrowserClaim(int kotId, bool manual = false) =>
        (await Service(s => s.BrowserClaimBlockAsync(kotId, PrintClaimKind.Kot, manual)))?.Code;

    [Fact]
    public async Task Browsers_may_not_auto_print_while_the_server_prints()
    {
        var (_, kotId) = Ticket();

        Assert.Equal("SERVER_PRINTING_ENABLED", await BrowserClaim(kotId));
        Assert.Null(await BrowserClaim(kotId, manual: true));
    }

    [Fact]
    public async Task After_switching_off_a_server_printed_ticket_stays_printed()
    {
        var (printed, printedKot) = Ticket();
        var (failed, failedKot) = Ticket();
        await ProcessAsync(printed);
        _printer.Results.Enqueue(PrintSendResult.NotSent("offline"));
        await ProcessAsync(failed);
        PrintingKit.Settings(_sqlite, s => s.PrintFromServer = false);

        Assert.Equal("PRINT_ALREADY_DONE", await BrowserClaim(printedKot));
        Assert.Null(await BrowserClaim(failedKot));   // never reached the printer: QZ may print it
        var claims = await Service(s => s.ServerPrintedClaimsAsync());
        Assert.Equal((printedKot, "Kot", "Printed"), claims.Select(c => (c.KOTID, c.Kind, c.State)).Single());
    }

    // ---------------- settings ----------------

    private async Task<(SettingsDto? settings, ErrorDto? error)> SaveSettings(bool? server, string format)
    {
        using var db = _sqlite.Create();
        return await new SettingsService(db, PrintingKit.Audit(db)).UpdateAsync(new UpdateSettingsDto
        {
            KitchenMode = "Display", RestaurantName = "Test", ReceiptFormat = format, KotFormat = "Thermal80mm",
            PrintFromServer = server
        }, 1);
    }

    [Fact]
    public async Task A4_paper_cannot_be_combined_with_server_printing()
    {
        Assert.Equal("SERVER_PRINT_FORMAT_UNSUPPORTED", (await SaveSettings(true, "A4")).error!.Code);
    }

    [Fact]
    public async Task An_older_client_that_omits_the_switch_keeps_it_on()
    {
        var (settings, _) = await SaveSettings(null, "Thermal58mm");

        Assert.True(settings!.PrintFromServer);
    }

    [Fact]
    public async Task Only_installed_real_printers_can_be_saved()
    {
        using var db = _sqlite.Create();
        var config = new PrinterConfigService(db, _printer, PrintingKit.Audit(db));

        Assert.Equal("PRINTER_NOT_FOUND",
            (await config.UpdateAsync(new UpdatePrinterConfigDto { KitchenPrinter = "Ghost" }, 1)).error!.Code);
        Assert.Equal("PRINTER_NOT_SUPPORTED",
            (await config.UpdateAsync(new UpdatePrinterConfigDto { KitchenPrinter = "Microsoft Print to PDF" }, 1)).error!.Code);
        Assert.Null(await config.TestPrintAsync("Bar", null));
        Assert.Equal(("Bar-58", "RMS Test Print (Bar)"), _printer.Sent.Single());
    }
}
