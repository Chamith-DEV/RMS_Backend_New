using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using RMS.API.Controllers;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Orders;

public class OrderLinesAndCustomerTests : IDisposable
{
    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private async Task<T> Orders<T>(Func<OrderService, Task<T>> call)
    {
        using var db = _sqlite.Create();
        return await call(PrintingKit.Orders(db));
    }

    private async Task<T> Customers<T>(Func<CustomerService, Task<T>> call)
    {
        using var db = _sqlite.Create();
        return await call(new CustomerService(db));
    }

    private int Customer(string name, string phone)
    {
        using var db = _sqlite.Create();
        var customer = new Customer { Name = name, Phone = phone };
        db.Customers.Add(customer);
        db.SaveChanges();
        return customer.CustomerID;
    }

    private int Order(Action<Support.OrderBuilder>? build = null)
    {
        using var db = _sqlite.Create();
        var builder = Seed.Order().Item(800m);
        build?.Invoke(builder);
        return builder.Build(db).OrderID;
    }

    // ---------------- line totals ----------------

    [Fact]
    public async Task Line_totals_are_before_discounts_and_add_up_to_the_subtotal()
    {
        int orderId;
        using (var db = _sqlite.Create())
        {
            db.Modifiers.Add(new Modifier { ModifierID = 1, Name = "Cheese", ExtraPrice = 50m });
            db.SaveChanges();
            orderId = Seed.Order()
                .Item(500m, qty: 2, modifierExtra: 50m, modifierQty: 2)
                .ItemDiscount(DiscountType.Percentage, 10m, applied: 120m)
                .Item(300m)
                .Item(900m, voided: true)
                .OrderDiscount(DiscountType.FixedAmount, 100m, applied: 100m)
                .Build(db).OrderID;
        }

        var order = await Orders(s => s.GetOrderByIdAsync(orderId));
        using var read = _sqlite.Create();
        var totals = await new BillingCalculator(read).CalculateAsync(orderId);

        Assert.Equal(new[] { 1200m, 300m, 0m }, order!.Items.OrderByDescending(i => i.LineTotal).Select(i => i.LineTotal));
        Assert.Equal(1500m, totals!.Subtotal);
        Assert.Equal(totals.Subtotal, order.Items.Sum(i => i.LineTotal));
        Assert.Equal(1280m, totals.GrandTotal);   // 1500 - 120 - 100, no tax
    }

    [Fact]
    public async Task A_paid_orders_lines_still_add_up_to_its_closing_snapshot()
    {
        int orderId;
        using (var db = _sqlite.Create())
            orderId = Seed.Order().Item(500m, qty: 2).Item(300m).Item(900m, voided: true)
                .PaidAt(DateTime.UtcNow).Snapshot(1300m, 0m, 0m, 0m).Total(1300m).Build(db).OrderID;

        var order = await Orders(s => s.GetOrderByIdAsync(orderId));

        Assert.Equal(1300m, order!.Items.Sum(i => i.LineTotal));
    }

    // ---------------- price preview ----------------

    private (int menuItemId, decimal price) MenuWithModifier()
    {
        using var db = _sqlite.Create();
        var item = db.MenuItems.OrderBy(m => m.MenuItemID).First();
        db.Modifiers.Add(new Modifier { ModifierID = 7, Name = "Cheese", ExtraPrice = 75.50m });
        db.MenuItemModifiers.Add(new MenuItemModifier { MenuItemID = item.MenuItemID, ModifierID = 7 });
        db.SaveChanges();
        return (item.MenuItemID, item.Price);
    }

    private static List<AddOrderItemDto> Cart(int menuItemId, int modifierId = 7) => new()
    {
        new() { MenuItemID = menuItemId, Quantity = 3, Modifiers = { new() { ModifierID = modifierId, Quantity = 2 } } },
        new() { MenuItemID = menuItemId, Quantity = 1 }
    };

    [Fact]
    public async Task The_preview_prices_a_cart_exactly_as_the_saved_order_does_and_writes_nothing()
    {
        var (menuItemId, price) = MenuWithModifier();
        int orderId;
        using (var db = _sqlite.Create()) orderId = Seed.Order().Build(db).OrderID;

        var (preview, error) = await Orders(s => s.PreviewPriceAsync(Cart(menuItemId)));

        Assert.Null(error);
        Assert.Equal(new[] { (price + 151m) * 3, price }, preview!.Lines.Select(l => l.LineTotal));
        Assert.Equal((price + 151m) * 3 + price, preview.Subtotal);
        using (var db = _sqlite.Create()) Assert.Equal(0, await db.OrderItems.CountAsync());

        var (order, addError) = await Orders(s => s.AddItemsAsync(orderId, Cart(menuItemId), 3));

        Assert.Null(addError);
        Assert.Equal(preview.Lines.Select(l => l.LineTotal).Order(), order!.Items.Select(i => i.LineTotal).Order());
        using var read = _sqlite.Create();
        Assert.Equal(preview.Subtotal, (await new BillingCalculator(read).CalculateAsync(orderId))!.Subtotal);
    }

    [Fact]
    public async Task The_preview_refuses_what_adding_would_refuse()
    {
        var (menuItemId, _) = MenuWithModifier();

        var (preview, error) = await Orders(s => s.PreviewPriceAsync(Cart(menuItemId, modifierId: 999)));
        Assert.Null(preview);
        Assert.Equal("INVALID_ITEM", error!.Code);

        var tooMany = Enumerable.Range(0, OrderService.MaxPreviewLines + 1)
            .Select(_ => new AddOrderItemDto { MenuItemID = menuItemId }).ToList();
        Assert.Equal("INVALID_ITEM", (await Orders(s => s.PreviewPriceAsync(tooMany))).error!.Code);
    }

    // ---------------- customer on an order ----------------

    private async Task<(int orders, decimal spent)> Stats(int customerId)
    {
        var detail = await Customers(s => s.GetCustomerByIdAsync(customerId));
        return (detail!.TotalOrders, detail.TotalSpent);
    }

    private List<AuditLog> Audits()
    {
        using var db = _sqlite.Create();
        return db.AuditLogs.Where(a => a.ActionType == AuditActions.OrderCustomerChanged)
            .OrderBy(a => a.AuditLogID).ToList();
    }

    [Fact]
    public async Task Attach_change_and_remove_move_the_counts_and_are_audited_once_each()
    {
        var nimal = Customer("Nimal Perera", "0771111111");
        var kamala = Customer("Kamala Silva", "0772222222");
        var orderId = Order();
        async Task Set(int? customerId, bool expectChange)
        {
            var (order, changed, error) = await Orders(s =>
                s.SetCustomerAsync(orderId, new SetOrderCustomerDto { CustomerID = customerId }));
            Assert.Null(error);
            Assert.Equal(expectChange, changed);
            Assert.Equal(customerId, order!.CustomerID);
        }

        await Set(nimal, true);
        await Set(nimal, false);   // same customer: nothing written
        Assert.Equal((1, 0m), await Stats(nimal));

        await Set(kamala, true);
        Assert.Equal((0, 0m), await Stats(nimal));
        Assert.Equal((1, 0m), await Stats(kamala));

        await Set(null, true);
        Assert.Equal((0, 0m), await Stats(kamala));
        Assert.Equal(3, Audits().Count);
        Assert.All(Audits(), a => Assert.DoesNotContain("077", $"{a.Summary} {a.Details}"));

        await Set(kamala, true);
        using (var db = _sqlite.Create())
        {
            var (_, payError, _) = await PrintingKit.Payments(db).ProcessPaymentAsync(
                orderId, new ProcessPaymentDto { PaymentMethod = "Card" }, 1, "Admin");
            Assert.Null(payError);
        }
        Assert.Equal((1, 800m), await Stats(kamala));
        Assert.Equal((0, 0m), await Stats(nimal));
    }

    [Fact]
    public async Task Paid_cancelled_and_unknown_are_refused()
    {
        var customer = Customer("Nimal Perera", "0771111111");
        var paid = Order(b => b.PaidAt(DateTime.UtcNow));
        var cancelled = Order();
        using (var db = _sqlite.Create())
        {
            db.Orders.Single(o => o.OrderID == cancelled).CancelledAt = DateTime.UtcNow;
            db.SaveChanges();
        }

        async Task<string?> Code(int orderId, int? customerId) => (await Orders(s =>
            s.SetCustomerAsync(orderId, new SetOrderCustomerDto { CustomerID = customerId }))).error?.Code;

        Assert.Equal("ORDER_ALREADY_PAID", await Code(paid, customer));
        Assert.Equal("ORDER_CANCELLED", await Code(cancelled, customer));
        Assert.Equal("NOT_FOUND", await Code(9999, customer));
        Assert.Equal("CUSTOMER_NOT_FOUND", await Code(Order(), 9999));
        Assert.Empty(Audits());
    }

    // ---------------- picker search ----------------

    [Fact]
    public async Task Search_needs_three_characters_and_returns_at_most_ten()
    {
        for (var i = 0; i < 12; i++) Customer($"Perera {i:D2}", $"07700000{i:D2}");

        foreach (var tooShort in new[] { null, "", "pe", " p e " })
            Assert.Equal("VALIDATION_ERROR",
                (await Customers(s => s.SearchCustomersAsync(tooShort, true))).error!.Code);

        Assert.Equal(10, (await Customers(s => s.SearchCustomersAsync("per", true))).results.Count);
    }

    [Fact]
    public async Task A_waiter_sees_the_last_four_digits_unless_the_whole_number_was_typed()
    {
        Customer("Nimal Perera", "0771234567");

        async Task<string> Phone(string q, bool mask) =>
            Assert.Single((await Customers(s => s.SearchCustomersAsync(q, mask))).results).Phone;

        Assert.Equal("******4567", await Phone("nimal", true));
        Assert.Equal("******4567", await Phone("0771", true));          // part of a number
        Assert.Equal("0771234567", await Phone("077 123 4567", true));  // they already know it
        Assert.Equal("0771234567", await Phone("nimal", false));        // Admin and Cashier
    }

    // ---------------- who may call what ----------------

    private static string? Roles(Type controller, string action) =>
        controller.GetMethod(action)!.GetCustomAttribute<AuthorizeAttribute>()?.Roles;

    [Fact]
    public void Waiters_get_the_picker_and_attach_but_not_the_customer_list_or_edit()
    {
        Assert.Contains("Waiter", Roles(typeof(CustomersController), nameof(CustomersController.Search))!);
        Assert.Contains("Waiter", Roles(typeof(OrdersController), nameof(OrdersController.SetCustomer))!);

        foreach (var action in new[]
                 {
                     nameof(CustomersController.GetAll), nameof(CustomersController.GetById),
                     nameof(CustomersController.Update), nameof(CustomersController.GetOrders),
                     nameof(CustomersController.GetReservations)
                 })
            Assert.DoesNotContain("Waiter", Roles(typeof(CustomersController), action)!);
    }

    [Fact]
    public void The_price_preview_is_rate_limited()
    {
        var limit = typeof(OrdersController).GetMethod(nameof(OrdersController.PricePreview))!
            .GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.Equal("PricePreviewRateLimit", limit?.PolicyName);
    }
}
