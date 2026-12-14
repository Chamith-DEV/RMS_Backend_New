namespace RMS.Application.DTOs;

// ---------------------------------------------------------------
// TABLE DTOs
// ---------------------------------------------------------------

public class RestaurantTableDto
{
    public int TableID { get; set; }
    public string TableNumber { get; set; } = string.Empty;
    public string? Section { get; set; }
    public string Status { get; set; } = string.Empty;
    // The booking that currently concerns this table, if any.
    public TableReservationDto? Reservation { get; set; }
}

public class TableReservationDto
{
    public int ReservationID { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly Time { get; set; }
    // Upcoming, Due, Overdue or CheckedIn.
    public string State { get; set; } = string.Empty;
    // True: no new walk-in order may be started on the table.
    public bool Blocked { get; set; }
    // Admin and Cashier always; Waiter after check-in.
    public string? CustomerName { get; set; }
}

// ---------------------------------------------------------------
// RESERVATION DTOs
// ---------------------------------------------------------------

public class ReservationDto
{
    public int ReservationID { get; set; }
    public int CustomerID { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public int TableID { get; set; }
    public string TableNumber { get; set; } = string.Empty;
    public string? Section { get; set; }
    public int CreatedByStaffID { get; set; }
    public string CreatedByStaffName { get; set; } = string.Empty;
    public DateOnly ReservationDate { get; set; }
    public TimeOnly ReservationTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal ReservationFee { get; set; }
    public DateTime CreatedAt { get; set; }
    // The non-cancelled order opened from this booking, if any.
    public int? OrderID { get; set; }
}

public class CreateReservationDto
{
    // Either link an existing customer or create one inline
    public int? ExistingCustomerID { get; set; }
    public CreateCustomerDto? NewCustomer { get; set; }

    public int TableID { get; set; }
    public DateOnly ReservationDate { get; set; }
    public TimeOnly ReservationTime { get; set; }
    // No fee here: the server takes it from Settings.
}

public class UpdateReservationDto
{
    public int TableID { get; set; }
    public DateOnly ReservationDate { get; set; }
    public TimeOnly ReservationTime { get; set; }
}

public class CreateTableDto
{
    public string TableNumber { get; set; } = string.Empty;
    public string? Section { get; set; }
}

public class UpdateTableDto
{
    public string TableNumber { get; set; } = string.Empty;
    public string? Section { get; set; }
    public string Status { get; set; } = "Available";
}

public class UpdateTableStatusDto
{
    public string Status { get; set; } = string.Empty;
}