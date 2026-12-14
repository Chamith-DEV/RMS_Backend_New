using System.Text;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Printing;

// Voiding an item the kitchen already has: when a VOID slip is queued and what is printed.
public class VoidSlipTests : IDisposable
{
    private sealed class CapturingPrinter : IPrintDispatcher
    {
        public readonly List<(string Document, string Text)> Printed = new();

        public bool IsSupported => true;

        public IReadOnlyList<string> GetPrinters() => new[] { "Kitchen-80", "Bar-58", "Till" };

        public PrintSendResult Send(string printerName, string documentName, byte[] data)
        {
            Printed.Add((documentName, Encoding.ASCII.GetString(data)));
            return PrintSendResult.Sent;
        }
    }

    private readonly SqliteTestDb _sqlite = new();
    private readonly CapturingPrinter _printer = new();
    private readonly FakeTime _time = new(DateTime.UtcNow);

    public VoidSlipTests() => PrintingKit.ServerPrintingOn(_sqlite);

    public void Dispose() => _sqlite.Dispose();

    // A dine-in order with two items, sent to the kitchen like the app does it.
    private async Task<(int orderId, List<int> items)> SentOrder(bool send = true)
    {
        int orderId;
        List<int> items;
        using (var db = _sqlite.Create())
        {
            var order = Seed.Order().DineIn().Item(500m, qty: 2).Item(300m).Build(db);
            orderId = order.OrderID;
            items = order.OrderItems.Select(i => i.OrderItemID).Order().ToList();
        }

        if (send)
        {
            using var db = _sqlite.Create();
            Assert.Null((await PrintingKit.Orders(db).SendToKitchenAsync(orderId, 3)).error);
        }

        return (orderId, items);
    }

    private async Task<string?> Void(int orderId, int itemId)
    {
        using var db = _sqlite.Create();
        return (await PrintingKit.Orders(db)
            .VoidItemAsync(orderId, itemId, new VoidOrderItemDto { Reason = "Changed their mind" }, 3)).error;
    }

    private async Task PrintAll()
    {
        _time.Advance(TimeSpan.FromSeconds(5));
        foreach (var job in PrintingKit.Jobs(_sqlite).Where(j => j.Status == PrintJobStatus.Pending))
        {
            using var db = _sqlite.Create();
            await PrintingKit.Processor(db, _printer, _time).ProcessAsync(job.PrintJobID);
        }
    }

    private List<PrintJob> Slips() =>
        PrintingKit.Jobs(_sqlite).Where(j => j.Type == PrintJobType.VoidSlip).ToList();

    [Fact]
    public async Task A_ticket_still_waiting_prints_with_the_item_marked_void_and_no_slip()
    {
        var (orderId, items) = await SentOrder();

        Assert.Null(await Void(orderId, items[0]));
        await PrintAll();

        Assert.Empty(Slips());
        var (_, ticket) = Assert.Single(_printer.Printed);
        Assert.Contains("KITCHEN TICKET", ticket);
        Assert.Contains("VOID 1. ", ticket);
        Assert.Contains("** VOIDED **", ticket);
    }

    [Fact]
    public async Task After_the_ticket_is_printed_each_void_gets_its_own_slip()
    {
        var (orderId, items) = await SentOrder();
        await PrintAll();
        _printer.Printed.Clear();

        Assert.Null(await Void(orderId, items[0]));
        Assert.Null(await Void(orderId, items[1]));

        Assert.Equal(items, Slips().Select(j => j.OrderItemID!.Value).Order());
        await PrintAll();
        Assert.Equal(2, _printer.Printed.Count);
        var (document, slip) = _printer.Printed[0];
        Assert.StartsWith("VOID KOT", document);
        Assert.Contains("DO NOT PREPARE", slip);
        Assert.Contains("Order No: #", slip);
        Assert.Contains("x2", slip);
        Assert.Contains("Void Time", slip);
        Assert.DoesNotContain("KITCHEN TICKET", slip);
    }

    [Fact]
    public async Task An_item_on_two_stations_gets_a_slip_at_each()
    {
        var (orderId, items) = await SentOrder();
        using (var db = _sqlite.Create())
        {
            var bar = new KitchenTicket { OrderID = orderId, Station = Station.Bar, SentAt = DateTime.UtcNow, DailyKOTNumber = 2 };
            bar.Items.Add(new KitchenTicketItem { OrderItemID = items[0] });
            db.KitchenTickets.Add(bar);
            db.SaveChanges();
        }
        await PrintAll();

        Assert.Null(await Void(orderId, items[0]));

        Assert.Equal(new[] { PrintTarget.Kitchen, PrintTarget.Bar }, Slips().Select(j => j.Target).Order());
    }

    [Fact]
    public async Task An_item_that_was_never_sent_prints_nothing()
    {
        var (orderId, items) = await SentOrder(send: false);

        Assert.Null(await Void(orderId, items[0]));

        Assert.Empty(PrintingKit.Jobs(_sqlite));
    }

    [Theory]
    [InlineData(false, true)]   // server printing off
    [InlineData(true, false)]   // kitchen screen mode without auto-print
    public async Task No_slip_when_kitchen_printing_is_not_automatic(bool printFromServer, bool autoPrintKot)
    {
        var (orderId, items) = await SentOrder();
        await PrintAll();
        PrintingKit.Settings(_sqlite, s =>
        {
            s.PrintFromServer = printFromServer;
            s.AutoPrintKot = autoPrintKot;
            s.KitchenMode = KitchenMode.Display;
        });

        Assert.Null(await Void(orderId, items[0]));

        Assert.Empty(Slips());
    }

    [Fact]
    public async Task A_rejected_void_leaves_no_slip()
    {
        var (orderId, items) = await SentOrder();
        await PrintAll();
        using (var db = _sqlite.Create())
        {
            db.Payments.Add(new Payment { OrderID = orderId, Amount = 1200m, ProcessedByStaffID = 1 });
            db.SaveChanges();
        }

        Assert.NotNull(await Void(orderId, items[0]));

        Assert.Empty(Slips());
    }

    [Fact]
    public async Task A_browser_cannot_print_a_slip_the_server_printed()
    {
        var (orderId, items) = await SentOrder();
        await PrintAll();
        Assert.Null(await Void(orderId, items[0]));
        await PrintAll();
        var kotId = Slips().Single().KOTID!.Value;

        using var db = _sqlite.Create();
        var service = new PrintJobService(db, PrintingKit.Tenders());

        Assert.Equal("PRINT_ALREADY_DONE",
            (await service.BrowserClaimBlockAsync(kotId, PrintClaimKind.Void, true, items[0]))?.Code);
        Assert.Null(await service.BrowserClaimBlockAsync(kotId, PrintClaimKind.Void, true, items[1]));
        Assert.Contains(await service.ServerPrintedClaimsAsync(),
            c => c.Kind == "Void" && c.OrderItemID == items[0]);
    }
}
