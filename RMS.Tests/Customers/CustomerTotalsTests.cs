using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Domain.DEntities;
using RMS.Tests.Support;

namespace RMS.Tests.Customers;

public class CustomerTotalsTests : IDisposable
{
    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return new(result);
        }
    }

    private readonly SqliteTestDb _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private int Customer(string phone = "0770000001", string name = "Kamal")
    {
        using var db = _sqlite.Create();
        var customer = new Customer { Name = name, Phone = phone };
        db.Customers.Add(customer);
        db.SaveChanges();
        return customer.CustomerID;
    }

    private void Order(int customerId, decimal paid = 0m, decimal refunded = 0m,
        bool closed = true, bool cancelled = false)
    {
        using var db = _sqlite.Create();
        var order = Seed.Order().Item(1000m).Build(db);
        order.CustomerID = customerId;
        order.PaidAt = closed && !cancelled && paid > 0 ? DateTime.UtcNow : null;
        order.CancelledAt = cancelled ? DateTime.UtcNow : null;
        if (paid > 0)
        {
            var payment = new Payment
            {
                OrderID = order.OrderID, Amount = paid, ProcessedByStaffID = 1,
                PaymentStatus = refunded == paid ? PaymentStatus.Refunded : PaymentStatus.Completed
            };
            db.Payments.Add(payment);
            db.SaveChanges();
            if (refunded > 0) Seed.Refund(db, payment.PaymentID, refunded, DateTime.UtcNow);
        }
        db.SaveChanges();
    }

    private async Task<List<CustomerDto>> All(params IInterceptor[] extra)
    {
        using var db = _sqlite.Create(extra);
        return await new CustomerService(db).GetAllCustomersAsync(null);
    }

    [Fact]
    public async Task Orders_exclude_cancelled_ones_and_spent_is_money_kept()
    {
        var id = Customer();
        Order(id, paid: 1000m);                       // kept 1000
        Order(id, paid: 800m, refunded: 300m);        // kept 500
        Order(id, paid: 600m, refunded: 600m);        // kept 0
        Order(id, paid: 200m, closed: false);         // open, part paid: not counted yet
        Order(id);                                    // open
        Order(id, cancelled: true);                   // not an order any more

        var listed = Assert.Single(await All());
        Assert.Equal((5, 1500m), (listed.TotalOrders, listed.TotalSpent));
        Assert.NotNull(listed.LastVisit);

        using var db = _sqlite.Create();
        var service = new CustomerService(db);
        var detail = await service.GetCustomerByIdAsync(id);
        var byPhone = await service.GetCustomerByPhoneAsync("0770000001");
        Assert.Equal((5, 1500m), (detail!.TotalOrders, detail.TotalSpent));
        Assert.Equal((5, 1500m), (byPhone!.TotalOrders, byPhone.TotalSpent));
    }

    [Fact]
    public async Task A_customer_with_nothing_shows_zeros()
    {
        Customer();

        var customer = Assert.Single(await All());

        Assert.Equal((0, 0m, 0, null),
            (customer.TotalOrders, customer.TotalSpent, customer.TotalReservations, customer.LastVisit));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public async Task The_list_runs_one_query_however_many_customers(int customers)
    {
        for (var i = 0; i < customers; i++)
            Order(Customer($"07700001{i:00}", $"Customer {i:00}"), paid: 100m);
        var counter = new CommandCounter();

        var result = await All(counter);

        Assert.Equal(customers, result.Count);
        Assert.All(result, c => Assert.Equal(100m, c.TotalSpent));
        Assert.Equal(1, counter.Count);
    }
}
