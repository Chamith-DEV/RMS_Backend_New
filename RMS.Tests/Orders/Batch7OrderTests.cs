using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Orders;

// Create-order error codes, and a fixed check that bills, payments and receipts come out as before.
public class Batch7OrderTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Create_order_errors_have_codes()
    {
        using var db = _sqlite.Create();
        var orders = PrintingKit.Orders(db);

        var noTable = await orders.CreateDineInOrderAsync(new CreateDineInOrderDto { TableID = 999 }, 1);
        var noDineInCustomer = await orders.CreateDineInOrderAsync(
            new CreateDineInOrderDto { TableID = 1, CustomerID = 999 }, 1);
        var noTakeawayCustomer = await orders.CreateTakeawayOrderAsync(
            new CreateTakeawayOrderDto { CustomerID = 999 }, 1);

        Assert.Equal("TABLE_NOT_FOUND", noTable.error!.Code);
        Assert.Equal("CUSTOMER_NOT_FOUND", noDineInCustomer.error!.Code);
        Assert.Equal("CUSTOMER_NOT_FOUND", noTakeawayCustomer.error!.Code);
    }

    // 2 x 500 plus 1 x 300 = 1300, tax 10% = 130, total 1430. Paid in cash, 100 refunded.
    // An item voided beforehand (server printing on) must not appear in any of the money.
    [Fact]
    public async Task Bill_payment_and_receipt_totals_are_unchanged()
    {
        PrintingKit.ServerPrintingOn(_sqlite);
        int orderId, voidedItem;
        using (var db = _sqlite.Create())
        {
            var order = Seed.Order().DineIn().WithTax("VAT", 10m)
                .Item(500m, qty: 2).Item(300m).Item(999m).Build(db);
            orderId = order.OrderID;
            voidedItem = order.OrderItems.Single(i => i.UnitPrice == 999m).OrderItemID;
        }
        using (var db = _sqlite.Create())
            Assert.Null((await PrintingKit.Orders(db).SendToKitchenAsync(orderId, 3)).error);
        using (var db = _sqlite.Create())
            Assert.Null((await PrintingKit.Orders(db)
                .VoidItemAsync(orderId, voidedItem, new VoidOrderItemDto { Reason = "x" }, 3)).error);

        PaymentDto payment;
        using (var db = _sqlite.Create())
        {
            var (paid, error, _) = await PrintingKit.Payments(db).ProcessPaymentAsync(
                orderId, new ProcessPaymentDto { PaymentMethod = "Cash", AmountTendered = 1500m }, 1, "Admin");
            Assert.Null(error);
            payment = paid!;
        }
        using (var db = _sqlite.Create())
            Seed.Refund(db, payment.PaymentID, 100m, DateTime.UtcNow);

        using var check = _sqlite.Create();
        var row = check.Payments.Single(p => p.PaymentID == payment.PaymentID);
        var receipt = (await new ReceiptService(check, new BillingCalculator(check),
            new SettingsService(check, PrintingKit.Audit(check))).GetReceiptAsync(payment.PaymentID)).receipt!;

        Assert.Equal((1430m, 130m, 0m, PaymentStatus.Completed),
            (row.Amount, row.TaxAmount, row.DiscountAmount, row.PaymentStatus));
        Assert.Equal((1300m, 0m, 130m, 1430m),
            (receipt.Subtotal, receipt.DiscountAmount, receipt.TaxAmount, receipt.GrandTotal));
        Assert.Equal((1430m, 100m, 1330m), (receipt.PaymentAmount, receipt.TotalRefunded, receipt.NetPaid));
        Assert.Equal(new[] { 1000m, 300m, 0m }, receipt.LineItems.Select(l => l.LineTotal));
    }
}
