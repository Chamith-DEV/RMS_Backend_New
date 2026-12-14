using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class CustomerService : ICustomerService
{
    private readonly RMSDbContext _db;

    public CustomerService(RMSDbContext db)
    {
        _db = db;
    }

    public async Task<List<CustomerDto>> GetAllCustomersAsync(string? search)
    {
        var query = _db.Customers.AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim().ToLower();
            // Phones are stored without whitespace; also match old rows that still contain spaces.
            var searchPhone = CustomerRegistration.NormalizePhone(search);
            query = query.Where(c =>
                c.Name.ToLower().Contains(search) ||
                c.Phone.Contains(search) ||
                (searchPhone.Length > 0 && c.Phone.Replace(" ", "").Contains(searchPhone)) ||
                (c.Email != null && c.Email.ToLower().Contains(search)));
        }

        return await Summaries(query.OrderBy(c => c.Name)).ToListAsync();
    }

    public async Task<CustomerDetailDto?> GetCustomerByIdAsync(int customerID)
    {
        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.CustomerID == customerID);

        if (customer == null) return null;

        var baseDto = await SummaryAsync(customer.CustomerID);

        var orders = await _db.Orders
            .Include(o => o.Payments)
            .Where(o => o.CustomerID == customerID)
            .OrderByDescending(o => o.OrderDateTime)
            .Take(10)
            .ToListAsync();

        var reservations = await _db.Reservations
            .Include(r => r.Table)
            .Where(r => r.CustomerID == customerID)
            .OrderByDescending(r => r.ReservationDate)
            .Take(10)
            .ToListAsync();

        return new CustomerDetailDto
        {
            CustomerID = baseDto.CustomerID,
            Name = baseDto.Name,
            Email = baseDto.Email,
            Phone = baseDto.Phone,
            CreatedAt = baseDto.CreatedAt,
            TotalOrders = baseDto.TotalOrders,
            TotalReservations = baseDto.TotalReservations,
            TotalSpent = baseDto.TotalSpent,
            LastVisit = baseDto.LastVisit,
            RecentOrders = orders.Select(o =>
            {
                var isPaid = o.PaidAt != null;
                var invoiceNumber = string.IsNullOrEmpty(o.InvoiceNumber)
                    ? null : o.InvoiceNumber;
                string? tableNumber = null;
                if (o is DineInOrder din)
                {
                    var table = _db.RestaurantTables.Find(din.TableID);
                    tableNumber = table?.TableNumber;
                }
                return new CustomerOrderSummaryDto
                {
                    OrderID = o.OrderID,
                    DailyOrderNumber = o.DailyOrderNumber,
                    OrderBusinessDate = o.OrderBusinessDate,
                    OrderType = o is DineInOrder ? "DineIn" : "Takeaway",
                    TableNumber = tableNumber,
                    TotalAmount = o.TotalAmount,
                    IsPaid = isPaid,
                    Status = o.CancelledAt != null ? "Cancelled" : isPaid ? "Paid" : "Open",
                    InvoiceNumber = invoiceNumber,
                    OrderDateTime = o.OrderDateTime
                };
            }).ToList(),
            RecentReservations = reservations.Select(r =>
                new CustomerReservationSummaryDto
                {
                    ReservationID = r.ReservationID,
                    TableNumber = r.Table?.TableNumber,
                    ReservationDate = r.ReservationDate,
                    ReservationTime = r.ReservationTime,
                    Status = r.Status.ToString(),
                    ReservationFee = r.ReservationFee,
                    CreatedAt = r.CreatedAt
                }).ToList()
        };
    }

    public async Task<CustomerDto?> GetCustomerByPhoneAsync(string phone)
    {
        var customer = await CustomerRegistration.FindByPhoneAsync(_db, phone);

        return customer == null ? null : await SummaryAsync(customer.CustomerID);
    }

    public async Task<CustomerLookupDto?> GetCustomerLookupByPhoneAsync(string phone)
    {
        var customer = await CustomerRegistration.FindByPhoneAsync(_db, phone);

        return customer == null ? null : new CustomerLookupDto
        {
            CustomerID = customer.CustomerID,
            Name = customer.Name,
            Phone = customer.Phone
        };
    }

    public const int MinSearchLength = 3;
    public const int MaxSearchResults = 10;

    public async Task<(List<CustomerLookupDto> results, ErrorDto? error)> SearchCustomersAsync(
        string? query, bool maskPhones)
    {
        var term = query?.Trim().ToLower() ?? string.Empty;
        var digits = CustomerRegistration.NormalizePhone(term);
        if (digits.Length < MinSearchLength)
            return (new(), CustomerRegistration.Invalid($"Type at least {MinSearchLength} characters."));

        // Phones are stored without whitespace; also match old rows that still contain spaces.
        var results = await _db.Customers.AsNoTracking()
            .Where(c => c.Name.ToLower().Contains(term) || c.Phone.Replace(" ", "").Contains(digits))
            .OrderBy(c => c.Name).ThenBy(c => c.CustomerID)
            .Take(MaxSearchResults)
            .Select(c => new CustomerLookupDto { CustomerID = c.CustomerID, Name = c.Name, Phone = c.Phone })
            .ToListAsync();

        if (maskPhones)
            foreach (var result in results)
                if (CustomerRegistration.NormalizePhone(result.Phone) != digits)
                    result.Phone = MaskPhone(result.Phone);

        return (results, null);
    }

    private static string MaskPhone(string phone)
    {
        var plain = CustomerRegistration.NormalizePhone(phone);
        return plain.Length > 4 ? "******" + plain[^4..] : "******";
    }

    public async Task<(CustomerDto? customer, ErrorDto? error)> CreateCustomerAsync(
        CreateCustomerDto dto)
    {
        var (customer, error) = await CustomerRegistration.CreateAsync(_db, dto);
        if (error != null)
            return (null, error);

        return (await SummaryAsync(customer!.CustomerID), null);
    }

    public async Task<(CustomerDto? customer, ErrorDto? error)> UpdateCustomerAsync(
        int customerID, UpdateCustomerDto dto)
    {
        var customer = await _db.Customers.FindAsync(customerID);
        if (customer == null)
            return (null, new ErrorDto { Code = "CUSTOMER_NOT_FOUND", Message = "Customer not found." });

        var invalid = CustomerRegistration.Validate(dto.Name, dto.Phone, dto.Email,
            out var name, out var phone, out var email);
        if (invalid != null) return (null, invalid);

        if (await CustomerRegistration.FindByPhoneAsync(_db, phone, customerID) != null)
            return (null, CustomerRegistration.PhoneTaken(CustomerRegistration.OtherPhoneExistsMessage));

        customer.Name = name;
        customer.Email = email;
        customer.Phone = phone;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            return (null, CustomerRegistration.PhoneTaken(CustomerRegistration.OtherPhoneExistsMessage));
        }

        return (await SummaryAsync(customer.CustomerID), null);
    }

    public async Task<List<CustomerOrderSummaryDto>> GetCustomerOrdersAsync(
        int customerID)
    {
        var orders = await _db.Orders
            .Include(o => o.Payments)
            .Where(o => o.CustomerID == customerID)
            .OrderByDescending(o => o.OrderDateTime)
            .ToListAsync();

        return orders.Select(o =>
        {
            var isPaid = o.PaidAt != null;
            var invoiceNumber = string.IsNullOrEmpty(o.InvoiceNumber)
                ? null : o.InvoiceNumber;
            string? tableNumber = null;
            if (o is DineInOrder din)
            {
                var table = _db.RestaurantTables.Find(din.TableID);
                tableNumber = table?.TableNumber;
            }
            return new CustomerOrderSummaryDto
            {
                OrderID = o.OrderID,
                DailyOrderNumber = o.DailyOrderNumber,
                OrderBusinessDate = o.OrderBusinessDate,
                OrderType = o is DineInOrder ? "DineIn" : "Takeaway",
                TableNumber = tableNumber,
                TotalAmount = o.TotalAmount,
                IsPaid = isPaid,
                Status = o.CancelledAt != null ? "Cancelled" : isPaid ? "Paid" : "Open",
                InvoiceNumber = invoiceNumber,
                OrderDateTime = o.OrderDateTime
            };
        }).ToList();
    }

    public async Task<List<CustomerReservationSummaryDto>>
        GetCustomerReservationsAsync(int customerID)
    {
        return await _db.Reservations
            .Include(r => r.Table)
            .Where(r => r.CustomerID == customerID)
            .OrderByDescending(r => r.ReservationDate)
            .Select(r => new CustomerReservationSummaryDto
            {
                ReservationID = r.ReservationID,
                TableNumber = r.Table != null ? r.Table.TableNumber : null,
                ReservationDate = r.ReservationDate,
                ReservationTime = r.ReservationTime,
                Status = r.Status.ToString(),
                ReservationFee = r.ReservationFee,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync();
    }

    private Task<CustomerDto> SummaryAsync(int customerID) =>
        Summaries(_db.Customers.Where(c => c.CustomerID == customerID)).FirstAsync();

    // One statement, however many customers.
    //   TotalOrders = orders that are not cancelled.
    //   TotalSpent  = money kept: on paid, not cancelled orders, payment amounts minus refunds.
    // Both statuses of a payment are summed; a fully refunded one nets to zero.
    private IQueryable<CustomerDto> Summaries(IQueryable<Customer> customers) =>
        customers.Select(c => new CustomerDto
        {
            CustomerID = c.CustomerID,
            Name = c.Name,
            Email = c.Email,
            Phone = c.Phone,
            CreatedAt = c.CreatedAt,
            TotalOrders = _db.Orders.Count(o => o.CustomerID == c.CustomerID && o.CancelledAt == null),
            TotalReservations = _db.Reservations.Count(r => r.CustomerID == c.CustomerID),
            // Two separate sums: SQL Server cannot sum over a sum.
            TotalSpent =
                _db.Payments
                    .Where(p => p.Order.CustomerID == c.CustomerID
                        && p.Order.PaidAt != null && p.Order.CancelledAt == null)
                    .Sum(p => p.Amount)
                - _db.Refunds
                    .Where(r => r.Payment.Order.CustomerID == c.CustomerID
                        && r.Payment.Order.PaidAt != null && r.Payment.Order.CancelledAt == null)
                    .Sum(r => r.Amount),
            LastVisit = _db.Orders
                .Where(o => o.CustomerID == c.CustomerID && o.PaidAt != null)
                .Max(o => (DateTime?)o.OrderDateTime)
        });
}
