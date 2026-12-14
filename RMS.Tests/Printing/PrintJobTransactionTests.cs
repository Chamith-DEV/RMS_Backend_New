using RMS.Application.DTOs;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Printing;

// A print job is saved in the same transaction as the send, payment or cancellation.
public class PrintJobTransactionTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public PrintJobTransactionTests() => PrintingKit.ServerPrintingOn(_sqlite);

    public void Dispose() => _sqlite.Dispose();

    private async Task<int> SendAsync(int orderId)
    {
        using var db = _sqlite.Create();
        var (tickets, error) = await PrintingKit.Orders(db).SendToKitchenAsync(orderId, 3);
        Assert.Null(error);
        return Assert.Single(tickets).KOTID;
    }

    private async Task<PaymentDto> PayAsync(int orderId, decimal amount)
    {
        using var db = _sqlite.Create();
        var (payment, error, _) = await PrintingKit.Payments(db).ProcessPaymentAsync(orderId,
            new ProcessPaymentDto { Amount = amount, PaymentMethod = "Cash", AmountTendered = amount }, 1, "Admin");
        Assert.Null(error);
        return payment!;
    }

    private async Task CancelAsync(int orderId, bool failCommit = false)
    {
        using var db = failCommit ? _sqlite.Create(new FailOnCommit()) : _sqlite.Create();
        var (_, _, error) = await PrintingKit.Orders(db).CancelOrderAsync(orderId, new CancelOrderDto(), 1);
        Assert.Null(error);
    }

    private void SetJob(PrintJobStatus status, int attempts = 1)
    {
        using var db = _sqlite.Create();
        var job = db.PrintJobs.Single();
        job.Status = status;
        job.Attempts = attempts;
        db.SaveChanges();
    }

    // ---------------- send ----------------

    [Fact]
    public async Task Sending_to_the_kitchen_queues_one_ticket_job()
    {
        var kotId = await SendAsync(PrintingKit.Order(_sqlite, dineIn: true));

        var job = Assert.Single(PrintingKit.Jobs(_sqlite));
        Assert.Equal((PrintJobType.Kot, PrintTarget.Kitchen, PrintJobStatus.Pending), (job.Type, job.Target, job.Status));
        Assert.Equal(kotId, job.KOTID);
    }

    [Theory]
    [InlineData(false, KitchenMode.PrintOnly, true, 0)]   // switch off
    [InlineData(true, KitchenMode.Display, false, 0)]     // auto-print off
    [InlineData(true, KitchenMode.PrintOnly, false, 1)]   // print only always prints
    public async Task Ticket_jobs_follow_the_settings(bool server, KitchenMode mode, bool autoKot, int expected)
    {
        PrintingKit.Settings(_sqlite, s =>
        {
            s.PrintFromServer = server;
            s.KitchenMode = mode;
            s.AutoPrintKot = autoKot;
        });

        await SendAsync(PrintingKit.Order(_sqlite, dineIn: true));

        Assert.Equal(expected, PrintingKit.Jobs(_sqlite).Count);
    }

    [Fact]
    public async Task A_send_that_does_not_commit_leaves_no_ticket_and_no_job()
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: true);

        using (var db = _sqlite.Create(new FailOnCommit()))
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => PrintingKit.Orders(db).SendToKitchenAsync(orderId, 3));

        using var check = _sqlite.Create();
        Assert.Empty(check.KitchenTickets);
        Assert.Empty(check.PrintJobs);
    }

    // ---------------- payment ----------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Paying_queues_the_receipt_for_dine_in_and_takeaway(bool dineIn)
    {
        var payment = await PayAsync(PrintingKit.Order(_sqlite, dineIn), 1000m);

        Assert.True(payment.ReceiptQueued);
        var job = Assert.Single(PrintingKit.Jobs(_sqlite));
        Assert.Equal((PrintJobType.Receipt, PrintTarget.Receipt), (job.Type, job.Target));
        Assert.Equal(payment.PaymentID, job.PaymentID);
    }

    [Fact]
    public async Task Each_part_payment_queues_its_own_receipt()
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: false);

        foreach (var amount in new[] { 400m, 600m })
        {
            using var db = _sqlite.Create();
            var (payment, error, _) = await PrintingKit.Payments(db).ProcessPartialPaymentAsync(orderId,
                new ProcessPartialPaymentDto { Amount = amount, PaymentMethod = "Card" }, 1, "Admin");
            Assert.Null(error);
            Assert.True(payment!.ReceiptQueued);
        }

        Assert.Equal(2, PrintingKit.Jobs(_sqlite).Count);
    }

    [Fact]
    public async Task No_receipt_job_when_automatic_receipts_are_off()
    {
        PrintingKit.Settings(_sqlite, s => s.AutoPrintReceipt = false);

        var payment = await PayAsync(PrintingKit.Order(_sqlite, dineIn: true), 1000m);

        Assert.False(payment.ReceiptQueued);
        Assert.Empty(PrintingKit.Jobs(_sqlite));
    }

    [Fact]
    public async Task A_payment_that_does_not_commit_leaves_no_payment_and_no_job()
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: true);

        using (var db = _sqlite.Create(new FailOnCommit()))
            await Assert.ThrowsAsync<InvalidOperationException>(() => PrintingKit.Payments(db).ProcessPaymentAsync(
                orderId, new ProcessPaymentDto { Amount = 1000m, PaymentMethod = "Cash", AmountTendered = 1000m }, 1, "Admin"));

        using var check = _sqlite.Create();
        Assert.Empty(check.Payments);
        Assert.Empty(check.PrintJobs);
    }

    // ---------------- cancel ----------------

    [Fact]
    public async Task Cancelling_before_the_ticket_printed_drops_it_and_prints_no_slip()
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: true);
        await SendAsync(orderId);

        await CancelAsync(orderId);

        var job = Assert.Single(PrintingKit.Jobs(_sqlite));
        Assert.Equal((PrintJobType.Kot, PrintJobStatus.Cancelled), (job.Type, job.Status));
    }

    [Theory]
    [InlineData(PrintJobStatus.Printed)]
    [InlineData(PrintJobStatus.Printing)]   // the worker claimed it first
    [InlineData(PrintJobStatus.Failed)]     // after an attempt it may be on paper
    [InlineData(PrintJobStatus.Pending)]    // waiting for a retry
    public async Task Cancelling_after_an_attempt_queues_a_cancellation_slip(PrintJobStatus status)
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: true);
        var kotId = await SendAsync(orderId);
        SetJob(status);

        await CancelAsync(orderId);

        var slip = Assert.Single(PrintingKit.Jobs(_sqlite), j => j.Type == PrintJobType.CancelSlip);
        Assert.Equal((kotId, PrintJobStatus.Pending), (slip.KOTID, slip.Status));
        var kot = Assert.Single(PrintingKit.Jobs(_sqlite), j => j.Type == PrintJobType.Kot);
        Assert.Equal(status is PrintJobStatus.Printed or PrintJobStatus.Printing ? status : PrintJobStatus.Cancelled,
            kot.Status);
    }

    [Fact]
    public async Task A_cancel_that_does_not_commit_leaves_the_queue_as_it_was()
    {
        var orderId = PrintingKit.Order(_sqlite, dineIn: true);
        await SendAsync(orderId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => CancelAsync(orderId, failCommit: true));

        var job = Assert.Single(PrintingKit.Jobs(_sqlite));
        Assert.Equal((PrintJobType.Kot, PrintJobStatus.Pending), (job.Type, job.Status));
    }
}
