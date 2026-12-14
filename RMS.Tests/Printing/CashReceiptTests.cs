using System.Text;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Printing;

// "Cash received" and "Change" on the receipt printed at payment time. The amounts live in server
// memory only.
public class CashReceiptTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();
    private readonly FakeDispatcher _printer = new();
    private readonly FakeTime _time = new(DateTime.UtcNow);
    private readonly CashTenderMemory _tenders;
    private readonly List<string> _printed = new();

    private static readonly PrintPermissions All = new(Receipts: true, Kitchen: true);

    public CashReceiptTests()
    {
        PrintingKit.ServerPrintingOn(_sqlite);
        _tenders = new CashTenderMemory(_time);
    }

    public void Dispose() => _sqlite.Dispose();

    // An order of 800.00, nothing paid.
    private int Order()
    {
        using var db = _sqlite.Create();
        return Seed.Order().Item(800m).Build(db).OrderID;
    }

    private async Task<PaymentDto> PayAsync(int orderId, string method, decimal? tendered)
    {
        using var db = _sqlite.Create();
        var (payment, error, _) = await PrintingKit.Payments(db, _tenders).ProcessPaymentAsync(
            orderId, new ProcessPaymentDto { PaymentMethod = method, AmountTendered = tendered }, 1, "Admin");
        Assert.Null(error);
        return payment!;
    }

    private async Task<PaymentDto> PayPartAsync(int orderId, decimal amount, decimal tendered)
    {
        using var db = _sqlite.Create();
        var (payment, error, _) = await PrintingKit.Payments(db, _tenders).ProcessPartialPaymentAsync(orderId,
            new ProcessPartialPaymentDto { Amount = amount, PaymentMethod = "Cash", AmountTendered = tendered },
            1, "Admin");
        Assert.Null(error);
        return payment!;
    }

    private int LastJobId() => PrintingKit.Jobs(_sqlite).Last().PrintJobID;

    // Prints a job and returns the document as text.
    private async Task<string> PrintAsync(int jobId, ICashTenderMemory? tenders = null)
    {
        using var db = _sqlite.Create();
        var capture = new Capture(_printed);
        _time.Advance(TimeSpan.FromSeconds(5));   // the job was queued after the test clock was set
        var change = await PrintingKit.Processor(db, capture, _time, tenders ?? _tenders).ProcessAsync(jobId);
        Assert.Equal("Printed", change?.Status);
        return _printed.Last();
    }

    private async Task<int> ReprintAsync(int paymentId, bool includeCash)
    {
        using var db = _sqlite.Create();
        var (job, error) = await new PrintJobService(db, _tenders).ReprintAsync(
            new ReprintRequestDto { Type = "Receipt", PaymentID = paymentId, IncludeCash = includeCash }, All, 1);
        Assert.Null(error);
        return job!.PrintJobID;
    }

    private static void AssertLine(string document, string label, string amount) =>
        Assert.Contains(document.Split('\n'), l => l.Contains(label) && l.TrimEnd().EndsWith(amount));

    private static void AssertNoCashLines(string document)
    {
        Assert.DoesNotContain("Cash received", document);
        Assert.DoesNotContain("Change", document);
    }

    [Theory]
    [InlineData("Thermal80mm")]
    [InlineData("Thermal58mm")]
    public async Task A_cash_receipt_shows_cash_received_and_change(string format)
    {
        PrintingKit.Settings(_sqlite, s => s.ReceiptFormat = format);
        var payment = await PayAsync(Order(), "Cash", 1000m);

        var document = await PrintAsync(LastJobId());

        Assert.Equal(200m, payment.ChangeDue);
        AssertLine(document, "Cash received", "1,000.00");
        AssertLine(document, "Change", "200.00");
        Assert.DoesNotContain("Paid this payment", document);   // one payment: nothing extra
    }

    [Fact]
    public async Task Exact_cash_prints_zero_change()
    {
        await PayAsync(Order(), "Cash", 800m);

        var document = await PrintAsync(LastJobId());

        AssertLine(document, "Change", "0.00");
    }

    [Theory]
    [InlineData("Card")]
    [InlineData("QR")]
    public async Task Card_and_QR_receipts_have_no_cash_lines(string method)
    {
        var payment = await PayAsync(Order(), method, 1000m);   // tendered is ignored

        AssertNoCashLines(await PrintAsync(LastJobId()));
        Assert.Null(_tenders.Find(payment.PaymentID));
    }

    [Fact]
    public async Task Retry_of_a_failed_receipt_keeps_the_cash_lines()
    {
        await PayAsync(Order(), "Cash", 1000m);
        var jobId = LastJobId();
        for (var i = 0; i < 4; i++) _printer.Results.Enqueue(PrintSendResult.NotSent("Offline."));
        for (var attempt = 0; attempt < 4; attempt++)
        {
            _time.Advance(TimeSpan.FromMinutes(3));
            using var db = _sqlite.Create();
            await PrintingKit.Processor(db, _printer, _time, _tenders).ProcessAsync(jobId);
        }
        using (var db = _sqlite.Create())
        {
            var (job, error) = await new PrintJobService(db, _tenders).RetryAsync(jobId, All);
            Assert.Null(error);
            Assert.Equal("Pending", job!.Status);
        }
        _time.Advance(TimeSpan.FromSeconds(1));

        AssertLine(await PrintAsync(jobId), "Change", "200.00");
    }

    [Fact]
    public async Task A_manual_reprint_has_no_cash_lines_but_the_success_screen_reprint_has()
    {
        var payment = await PayAsync(Order(), "Cash", 1000m);
        await PrintAsync(LastJobId());

        var history = await ReprintAsync(payment.PaymentID, includeCash: false);
        AssertNoCashLines(await PrintAsync(history));

        var successScreen = await ReprintAsync(payment.PaymentID, includeCash: true);
        AssertLine(await PrintAsync(successScreen), "Change", "200.00");
    }

    [Fact]
    public async Task Each_part_payment_prints_its_own_amounts()
    {
        var orderId = Order();
        var first = await PayPartAsync(orderId, 300m, 500m);
        var firstJob = LastJobId();
        await PayAsync(orderId, "Cash", 600m);   // the remaining 500
        var secondJob = LastJobId();

        var one = await PrintAsync(firstJob);
        var two = await PrintAsync(secondJob);

        Assert.Equal(200m, first.ChangeDue);
        AssertLine(one, "Paid this payment", "300.00");
        AssertLine(one, "Cash received", "500.00");
        AssertLine(one, "Change", "200.00");
        AssertLine(two, "Paid this payment", "500.00");
        AssertLine(two, "Cash received", "600.00");
        AssertLine(two, "Change", "100.00");
    }

    [Fact]
    public async Task After_a_restart_the_receipt_prints_without_the_lines_and_without_an_error()
    {
        await PayAsync(Order(), "Cash", 1000m);
        var jobId = LastJobId();

        var document = await PrintAsync(jobId, new CashTenderMemory(_time));   // empty, as after a restart

        AssertNoCashLines(document);
        var job = PrintingKit.Jobs(_sqlite).Single(j => j.PrintJobID == jobId);
        Assert.Equal((PrintJobStatus.Printed, (string?)null), (job.Status, job.LastError));
    }

    [Fact]
    public async Task A_receipt_has_no_cash_amounts_unless_a_print_asks_for_them()
    {
        var payment = await PayAsync(Order(), "Cash", 1000m);
        Assert.NotNull(_tenders.Find(payment.PaymentID));

        using var db = _sqlite.Create();
        var (receipt, _) = await new ReceiptService(db, new BillingCalculator(db),
            new SettingsService(db, PrintingKit.Audit(db))).GetReceiptAsync(payment.PaymentID);

        Assert.Equal(((decimal?)null, (decimal?)null), (receipt!.CashReceived, receipt.ChangeDue));
    }

    [Fact]
    public async Task The_amounts_expire()
    {
        var payment = await PayAsync(Order(), "Cash", 1000m);
        Assert.NotNull(_tenders.Find(payment.PaymentID));

        _time.Advance(CashTenderMemory.KeepFor);

        Assert.Null(_tenders.Find(payment.PaymentID));
    }

    [Fact]
    public async Task A_payment_that_does_not_commit_leaves_nothing_behind()
    {
        var orderId = Order();
        var remembered = new Recording(_tenders);
        using (var db = _sqlite.Create(new FailOnCommit()))
            await Assert.ThrowsAsync<InvalidOperationException>(() => PrintingKit.Payments(db, remembered)
                .ProcessPaymentAsync(orderId,
                    new ProcessPaymentDto { PaymentMethod = "Cash", AmountTendered = 1000m }, 1, "Admin"));

        var paymentId = Assert.Single(remembered.Ids);
        Assert.Null(_tenders.Find(paymentId));
    }

    private sealed class Capture(List<string> printed) : IPrintDispatcher
    {
        public bool IsSupported => true;
        public IReadOnlyList<string> GetPrinters() => new[] { "Till" };

        public PrintSendResult Send(string printerName, string documentName, byte[] data)
        {
            printed.Add(Encoding.ASCII.GetString(data));
            return PrintSendResult.Sent;
        }
    }

    private sealed class Recording(ICashTenderMemory inner) : ICashTenderMemory
    {
        public readonly List<int> Ids = new();
        public void Remember(int paymentId, decimal cashReceived, decimal changeDue)
        {
            Ids.Add(paymentId);
            inner.Remember(paymentId, cashReceived, changeDue);
        }
        public void Forget(int paymentId) => inner.Forget(paymentId);
        public CashTender? Find(int paymentId) => inner.Find(paymentId);
        public void IncludeInJob(int printJobId) => inner.IncludeInJob(printJobId);
        public bool IsIncludedInJob(int printJobId) => inner.IsIncludedInJob(printJobId);
    }
}
