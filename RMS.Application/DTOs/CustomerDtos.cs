namespace RMS.Application.DTOs;

public class CustomerDto
{
    public int CustomerID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Phone { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public int TotalOrders { get; set; }
    public int TotalReservations { get; set; }
    public decimal TotalSpent { get; set; }
    public DateTime? LastVisit { get; set; }
}

public class CustomerDetailDto : CustomerDto
{
    public List<CustomerOrderSummaryDto> RecentOrders { get; set; } = new();
    public List<CustomerReservationSummaryDto> RecentReservations { get; set; } = new();
}

public class CustomerOrderSummaryDto
{
    public int OrderID { get; set; }
    public int DailyOrderNumber { get; set; }
    public DateOnly OrderBusinessDate { get; set; }
    public string OrderType { get; set; } = string.Empty;
    public string? TableNumber { get; set; }
    public decimal TotalAmount { get; set; }
    public bool IsPaid { get; set; }
    // "Cancelled", "Paid" or "Open".
    public string Status { get; set; } = string.Empty;
    public string? InvoiceNumber { get; set; }
    public DateTime OrderDateTime { get; set; }
}

public class CustomerReservationSummaryDto
{
    public int ReservationID { get; set; }
    public string? TableNumber { get; set; }
    public DateOnly ReservationDate { get; set; }
    public TimeOnly ReservationTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal ReservationFee { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CreateCustomerDto
{
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Phone { get; set; } = string.Empty;
}

public class UpdateCustomerDto
{
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Phone { get; set; } = string.Empty;
}

// What a Waiter may see when looking a customer up by phone for a takeaway order:
// no spend, email, counts or history.
public class CustomerLookupDto
{
    public int CustomerID { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
}
