using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class ReservationService : IReservationService
{
    private readonly RMSDbContext _db;
    private readonly IBusinessClock _clock;
    private readonly IAuditService _audit;

    public ReservationService(RMSDbContext db, IBusinessClock clock, IAuditService audit)
    {
        _db = db;
        _clock = clock;
        _audit = audit;
    }

    // ---------------------------------------------------------------
    // TABLES
    // ---------------------------------------------------------------

    public async Task<List<RestaurantTableDto>> GetAllTablesAsync(string? role = null)
    {
        var tables = await _db.RestaurantTables
            .Select(t => MapTableToDto(t))
            .ToListAsync();
        return await WithReservationsAsync(tables, role);
    }

    public async Task<List<RestaurantTableDto>> GetAvailableTablesAsync(string? role = null)
    {
        var tables = await _db.RestaurantTables
            .Where(t => t.Status == TableStatus.Available)
            .Select(t => MapTableToDto(t))
            .ToListAsync();
        return await WithReservationsAsync(tables, role);
    }

    public async Task<RestaurantTableDto?> GetTableByIdAsync(int id, string? role = null)
    {
        var table = await _db.RestaurantTables.FindAsync(id);
        if (table == null) return null;
        return (await WithReservationsAsync(new List<RestaurantTableDto> { MapTableToDto(table) }, role))[0];
    }

    // Adds the booking that concerns each table. Nothing is filtered out.
    private async Task<List<RestaurantTableDto>> WithReservationsAsync(
        List<RestaurantTableDto> tables, string? role)
    {
        var holds = await ReservationWindow.LoadByTableAsync(_db, _clock);
        foreach (var table in tables)
        {
            if (!holds.TryGetValue(table.TableID, out var hold)) continue;

            var showName = role is "Admin" or "Cashier"
                || (role == "Waiter" && hold.State == ReservationWindow.CheckedIn);

            table.Reservation = new TableReservationDto
            {
                ReservationID = hold.ReservationID,
                Date = hold.Date,
                Time = hold.Time,
                State = hold.State,
                Blocked = hold.Blocks,
                CustomerName = showName ? hold.CustomerName : null
            };
        }
        return tables;
    }

    public async Task<(RestaurantTableDto? table, string? error)> CreateTableAsync(
        CreateTableDto dto)
    {
        // Table number must be unique
        var exists = await _db.RestaurantTables
            .AnyAsync(t => t.TableNumber == dto.TableNumber);
        if (exists)
            return (null, $"Table number '{dto.TableNumber}' already exists.");

        var table = new RestaurantTable
        {
            TableNumber = dto.TableNumber,
            Section = dto.Section,
            Status = TableStatus.Available
        };

        _db.RestaurantTables.Add(table);
        await _db.SaveChangesAsync();

        // Tier B: best effort, after the change is saved.
        await _audit.RecordBestEffortAsync(new AuditEntry(AuditActions.TableCreated, "RestaurantTable",
            table.TableID, $"Created table {table.TableNumber}"));

        return (MapTableToDto(table), null);
    }

    public const string TableHasOpenOrderMessage =
        "Cannot change the status of a table that has an open dine-in order.";
    public const string InvalidTableTransitionMessage =
        "You are not allowed to make this table status change.";
    public const string TableHasHistoryMessage =
        "Cannot delete a table that has orders or reservations on record.";

    // Single home for the manual table-status rules (used by PUT and PATCH).
    // Returns an error message, or null when the change is allowed. A no-op change is allowed.
    // Payment, order creation and check-in set table status directly and do not come through here.
    private async Task<string?> CheckManualStatusChangeAsync(
        RestaurantTable table, TableStatus newStatus, string? role)
    {
        if (table.Status == newStatus)
            return null;

        // Rule 1: a table with an unpaid dine-in order cannot be freed, reserved or set to cleaning.
        if (newStatus is TableStatus.Available or TableStatus.Reserved or TableStatus.Cleaning)
        {
            var hasOpenOrder = await _db.DineInOrders
                .AnyAsync(d => d.TableID == table.TableID && d.PaidAt == null && d.CancelledAt == null);
            if (hasOpenOrder)
                return TableHasOpenOrderMessage;
        }

        var isAdmin = string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase);
        if (isAdmin)
            return null;

        // Rule 2: only Admin may set Occupied manually.
        // Rule 3: everyone else may only move Cleaning -> Available.
        if (newStatus == TableStatus.Occupied
            || !(table.Status == TableStatus.Cleaning && newStatus == TableStatus.Available))
            return InvalidTableTransitionMessage;

        return null;
    }

    public async Task<(RestaurantTableDto? table, string? error)> UpdateTableAsync(
        int id, UpdateTableDto dto, string? role)
    {
        var table = await _db.RestaurantTables.FindAsync(id);
        if (table == null)
            return (null, "Table not found.");

        // If changing the table number check it's not taken by another table
        var duplicate = await _db.RestaurantTables
            .AnyAsync(t => t.TableNumber == dto.TableNumber && t.TableID != id);
        if (duplicate)
            return (null, $"Table number '{dto.TableNumber}' is already used by another table.");

        if (!Enum.TryParse<TableStatus>(dto.Status, ignoreCase: true, out var status)
            || !Enum.IsDefined(status))
            return (null, "Invalid status. Use Available, Occupied, Reserved, or Cleaning.");

        var statusError = await CheckManualStatusChangeAsync(table, status, role);
        if (statusError != null)
            return (null, statusError);

        var oldNumber = table.TableNumber;
        var oldSection = table.Section;

        table.TableNumber = dto.TableNumber;
        table.Section = dto.Section;
        table.Status = status;

        await _db.SaveChangesAsync();

        // Only number/section edits are audited; status flips are day-to-day operation, not configuration.
        if (oldNumber != table.TableNumber || oldSection != table.Section)
            await _audit.RecordBestEffortAsync(new AuditEntry(AuditActions.TableUpdated, "RestaurantTable", id,
                $"Edited table {oldNumber}")
            {
                Details = AuditEntry.D(
                    ("tableNumber", new { before = oldNumber, after = table.TableNumber }),
                    ("section", new { before = oldSection, after = table.Section }))
            });
        return (MapTableToDto(table), null);
    }

    public async Task<(RestaurantTableDto? table, string? error)> UpdateTableStatusAsync(
        int id, string status, string? role)
    {
        var table = await _db.RestaurantTables.FindAsync(id);
        if (table == null)
            return (null, "Table not found.");

        if (!Enum.TryParse<TableStatus>(status, ignoreCase: true, out var parsedStatus)
            || !Enum.IsDefined(parsedStatus))
            return (null, "Invalid status. Use Available, Occupied, Reserved, or Cleaning.");

        var statusError = await CheckManualStatusChangeAsync(table, parsedStatus, role);
        if (statusError != null)
            return (null, statusError);

        table.Status = parsedStatus;
        await _db.SaveChangesAsync();
        return (MapTableToDto(table), null);
    }

    public async Task<(bool success, string? error)> DeleteTableAsync(int id)
    {
        var table = await _db.RestaurantTables.FindAsync(id);
        if (table == null)
            return (false, "Table not found.");

        // Block deletion if the table is currently occupied
        if (table.Status == TableStatus.Occupied)
            return (false, "Cannot delete a table that is currently occupied.");

        // Block deletion if there are future confirmed reservations on this table
        var hasReservations = await _db.Reservations
            .AnyAsync(r => r.TableID == id
                && r.Status == ReservationStatus.Confirmed
                && r.ReservationDate >= _clock.CurrentBusinessDate());

        if (hasReservations)
            return (false, "Cannot delete a table that has upcoming reservations.");

        // Past and cancelled orders and reservations still point at the table.
        var hasHistory = await _db.DineInOrders.AnyAsync(o => o.TableID == id)
            || await _db.Reservations.AnyAsync(r => r.TableID == id);
        if (hasHistory)
            return (false, TableHasHistoryMessage);

        _db.RestaurantTables.Remove(table);
        await _db.SaveChangesAsync();
        await _audit.RecordBestEffortAsync(new AuditEntry(AuditActions.TableDeleted, "RestaurantTable", id,
            $"Deleted table {table.TableNumber}"));
        return (true, null);
    }

    // ---------------------------------------------------------------
    // CUSTOMERS
    // ---------------------------------------------------------------

    public async Task<CustomerDto?> GetCustomerByPhoneAsync(string phone)
    {
        var customer = await CustomerRegistration.FindByPhoneAsync(_db, phone);

        return customer == null ? null : MapCustomerToDto(customer);
    }

    public async Task<(CustomerDto? customer, string? error)> CreateCustomerAsync(CreateCustomerDto dto)
    {
        var (customer, error) = await CustomerRegistration.CreateAsync(_db, dto);
        if (error != null)
            return (null, error.Message);

        return (MapCustomerToDto(customer!), null);
    }

    // ---------------------------------------------------------------
    // RESERVATIONS
    // ---------------------------------------------------------------

    public async Task<List<ReservationDto>> GetAllReservationsAsync()
    {
        return await WithOrdersAsync(await _db.Reservations
            .Include(r => r.Customer)
            .Include(r => r.Table)
            .Include(r => r.CreatedByStaff)
            .OrderBy(r => r.ReservationDate)
            .ThenBy(r => r.ReservationTime)
            .Select(r => MapReservationToDto(r))
            .ToListAsync());
    }

    public async Task<List<ReservationDto>> GetTodaysReservationsAsync()
    {
        var today = _clock.CurrentBusinessDate();

        return await WithOrdersAsync(await _db.Reservations
            .Include(r => r.Customer)
            .Include(r => r.Table)
            .Include(r => r.CreatedByStaff)
            .Where(r => r.ReservationDate == today
                && r.Status != ReservationStatus.Cancelled
                && r.Status != ReservationStatus.NoShow)
            .OrderBy(r => r.ReservationTime)
            .Select(r => MapReservationToDto(r))
            .ToListAsync());
    }

    private async Task<List<ReservationDto>> WithOrdersAsync(List<ReservationDto> reservations)
    {
        var ids = reservations.Select(r => r.ReservationID).ToList();
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.ReservationID != null && ids.Contains(o.ReservationID.Value) && o.CancelledAt == null)
            .Select(o => new { o.ReservationID, o.OrderID })
            .ToListAsync();
        var byReservation = orders.GroupBy(o => o.ReservationID!.Value)
            .ToDictionary(g => g.Key, g => g.Max(o => o.OrderID));

        foreach (var r in reservations)
            if (byReservation.TryGetValue(r.ReservationID, out var orderId))
                r.OrderID = orderId;
        return reservations;
    }

    public async Task<ReservationDto?> GetReservationByIdAsync(int id)
    {
        var reservation = await _db.Reservations
            .Include(r => r.Customer)
            .Include(r => r.Table)
            .Include(r => r.CreatedByStaff)
            .FirstOrDefaultAsync(r => r.ReservationID == id);

        if (reservation == null) return null;
        return (await WithOrdersAsync(new List<ReservationDto> { MapReservationToDto(reservation) }))[0];
    }

    public async Task<(ReservationDto? reservation, string? error)> CreateReservationAsync(
        CreateReservationDto dto, int createdByStaffID)
    {
        // Must have either an existing customer or a new one to create
        if (dto.ExistingCustomerID == null && dto.NewCustomer == null)
            return (null, "Either ExistingCustomerID or NewCustomer must be provided.");

        // Confirm the table exists
        var table = await _db.RestaurantTables.FindAsync(dto.TableID);
        if (table == null)
            return (null, $"Table {dto.TableID} not found.");

        // Check for overlapping confirmed/checkedin reservations on that
        // table within a 2-hour window either side (across midnight too).
        // We do NOT block based on Table.Status alone — see design notes.
        if (await HasConflictAsync(dto.TableID, dto.ReservationDate, dto.ReservationTime, null))
            return (null, "That table already has a reservation within 2 hours of this time slot.");

        // Resolve customer
        int customerID;
        if (dto.ExistingCustomerID.HasValue)
        {
            var existing = await _db.Customers.FindAsync(dto.ExistingCustomerID.Value);
            if (existing == null)
                return (null, $"Customer {dto.ExistingCustomerID} not found.");
            customerID = existing.CustomerID;
        }
        else
        {
            var (newCustomer, customerError) =
                await CustomerRegistration.CreateAsync(_db, dto.NewCustomer!);
            if (customerError != null)
                return (null, customerError.Message);
            customerID = newCustomer!.CustomerID;
        }

        // The fee quoted today is the fee billed later, even if the setting changes.
        var fee = await _db.RestaurantSettings.AsNoTracking()
            .Where(s => s.Id == RestaurantSettings.SingletonId)
            .Select(s => s.ReservationFee)
            .FirstOrDefaultAsync();

        // Create the reservation
        var reservation = new Reservation
        {
            CustomerID = customerID,
            TableID = dto.TableID,
            CreatedByStaffID = createdByStaffID,
            ReservationDate = dto.ReservationDate,
            ReservationTime = dto.ReservationTime,
            Status = ReservationStatus.Confirmed,
            ReservationFee = fee,
            CreatedAt = DateTime.UtcNow
        };

        _db.Reservations.Add(reservation);
        await _db.SaveChangesAsync();

        return (await GetReservationByIdAsync(reservation.ReservationID), null);
    }

    public async Task<(ReservationDto? reservation, string? error)> UpdateReservationAsync(
        int id, UpdateReservationDto dto)
    {
        var reservation = await _db.Reservations.FindAsync(id);
        if (reservation == null)
            return (null, "Reservation not found.");

        if (reservation.Status != ReservationStatus.Confirmed)
            return (null, $"Cannot update a reservation with status '{reservation.Status}'.");

        // Check for conflicts on the new slot (excluding this reservation itself)
        if (await HasConflictAsync(dto.TableID, dto.ReservationDate, dto.ReservationTime, id))
            return (null, "That table already has a reservation within 2 hours of this time slot.");

        reservation.TableID = dto.TableID;
        reservation.ReservationDate = dto.ReservationDate;
        reservation.ReservationTime = dto.ReservationTime;

        await _db.SaveChangesAsync();
        return (await GetReservationByIdAsync(id), null);
    }

    private static ErrorDto Error(string message, string code) => new() { Message = message, Code = code };

    // The same row lock order creation takes, so check-in, cancel and "create order" take turns.
    private Task LockReservationAsync(int id) =>
        _db.Database
            .SqlQuery<int>($"SELECT ReservationID AS Value FROM Reservations WITH (UPDLOCK, ROWLOCK) WHERE ReservationID = {id}")
            .ToListAsync();

    private Task LockTableAsync(int tableId) =>
        _db.Database
            .SqlQuery<int>($"SELECT TableID AS Value FROM RestaurantTables WITH (UPDLOCK, ROWLOCK) WHERE TableID = {tableId}")
            .ToListAsync();

    private Task<bool> HasOpenOrderAsync(int tableId) =>
        _db.DineInOrders.AnyAsync(d => d.TableID == tableId && d.PaidAt == null && d.CancelledAt == null);

    public async Task<(bool success, ErrorDto? error)> CheckInAsync(int id)
    {
        // Returning without a commit rolls back when the transaction is disposed.
        await using var tx = await _db.Database.BeginTransactionAsync();
        await LockReservationAsync(id);
        _db.ChangeTracker.Clear();

        var reservation = await _db.Reservations
            .Include(r => r.Table)
            .FirstOrDefaultAsync(r => r.ReservationID == id);

        if (reservation == null)
            return (false, Error("Reservation not found.", "NOT_FOUND"));

        if (reservation.Status != ReservationStatus.Confirmed)
            return (false, Error($"Cannot check in a reservation with status '{reservation.Status}'.",
                "INVALID_RESERVATION_STATUS"));

        var since = _clock.UtcNow
            - ReservationWindow.StartUtc(_clock, reservation.ReservationDate, reservation.ReservationTime);
        if (since < -ReservationWindow.CheckInBefore)
        {
            var opens = reservation.ReservationDate.ToDateTime(reservation.ReservationTime)
                - ReservationWindow.CheckInBefore;
            return (false, Error($"Too early to check in. Check-in opens on {opens:yyyy-MM-dd} at {opens:HH:mm}.",
                "RESERVATION_CHECKIN_TOO_EARLY"));
        }
        if (since >= ReservationWindow.AutoCloseAfter)
            return (false, Error("This booking's time has passed. Change its time first, then check in.",
                "RESERVATION_CHECKIN_EXPIRED"));

        await LockTableAsync(reservation.TableID);
        if (await HasOpenOrderAsync(reservation.TableID))
            return (false, Error(
                $"Table {reservation.Table.TableNumber} still has an open order. Close it or move the booking to another table.",
                "TABLE_HAS_OPEN_ORDER"));

        reservation.Status = ReservationStatus.CheckedIn;

        // Mark the table as occupied now that the customer has arrived
        reservation.Table.Status = TableStatus.Occupied;

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return (true, null);
    }

    public async Task<(bool success, ErrorDto? error)> CancelAsync(int id) =>
        await CloseAsync(id, ReservationStatus.Cancelled, "cancel");

    public async Task<(bool success, ErrorDto? error)> NoShowAsync(int id) =>
        await CloseAsync(id, ReservationStatus.NoShow, "mark no-show for");

    // A Confirmed reservation can be cancelled or marked no-show. A CheckedIn one can only be
    // cancelled, and only while it has no order (the guests left again).
    private async Task<(bool success, ErrorDto? error)> CloseAsync(
        int id, ReservationStatus newStatus, string action)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        await LockReservationAsync(id);
        _db.ChangeTracker.Clear();

        var reservation = await _db.Reservations.FindAsync(id);
        if (reservation == null)
            return (false, Error("Reservation not found.", "NOT_FOUND"));

        var leftWithoutOrdering = newStatus == ReservationStatus.Cancelled
            && reservation.Status == ReservationStatus.CheckedIn
            && !await _db.Orders.AnyAsync(o => o.ReservationID == id && o.CancelledAt == null);

        if (reservation.Status != ReservationStatus.Confirmed && !leftWithoutOrdering)
            return (false, Error($"Cannot {action} a reservation with status '{reservation.Status}'.",
                "INVALID_RESERVATION_STATUS"));

        if (leftWithoutOrdering)
        {
            await LockTableAsync(reservation.TableID);
            var table = await _db.RestaurantTables.FindAsync(reservation.TableID);
            if (table is { Status: TableStatus.Occupied } && !await HasOpenOrderAsync(table.TableID))
                table.Status = TableStatus.Available;
        }

        reservation.Status = newStatus;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return (true, null);
    }

    public async Task<int> CloseExpiredAsync()
    {
        var now = _clock.UtcNow;
        var today = DateOnly.FromDateTime(_clock.ToLocal(now));
        // Yesterday and today only: old bookings left Confirmed before this feature are not rewritten.
        var from = today.AddDays(-1);

        var candidates = await _db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Confirmed
                && r.ReservationDate >= from && r.ReservationDate <= today)
            .Select(r => new { r.ReservationID, r.ReservationDate, r.ReservationTime })
            .ToListAsync();

        var expired = candidates
            .Where(r => now - ReservationWindow.StartUtc(_clock, r.ReservationDate, r.ReservationTime)
                >= ReservationWindow.AutoCloseAfter)
            .Select(r => r.ReservationID)
            .ToList();
        if (expired.Count == 0) return 0;

        // One transaction per booking: the status and its audit row are saved together.
        var closed = 0;
        foreach (var id in expired)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            // Conditional update: a booking changed in the meantime is left alone.
            var changed = await _db.Reservations
                .Where(r => r.ReservationID == id && r.Status == ReservationStatus.Confirmed)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, ReservationStatus.NoShow));
            if (changed == 0) continue;

            var booking = await _db.Reservations.AsNoTracking()
                .Where(r => r.ReservationID == id)
                .Select(r => new
                {
                    Table = r.Table.TableNumber,
                    Customer = r.Customer.Name,
                    r.CustomerID,
                    r.ReservationDate,
                    r.ReservationTime,
                    r.ReservationFee
                })
                .FirstAsync();

            var when = $"{booking.ReservationDate:yyyy-MM-dd} {booking.ReservationTime:HH:mm}";
            _audit.Record(new AuditEntry(AuditActions.ReservationAutoNoShow, "Reservation", id,
                $"Reservation #{id} for {booking.Customer}, table {booking.Table} at {when}, " +
                "marked no-show automatically")
            {
                ActorOverride = AuditActor.System,
                Details = AuditEntry.D(("table", booking.Table), ("date", booking.ReservationDate.ToString("yyyy-MM-dd")),
                    ("time", booking.ReservationTime.ToString("HH:mm")), ("customerId", booking.CustomerID),
                    ("customer", booking.Customer), ("fee", booking.ReservationFee))
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            closed++;
        }

        return closed;
    }

    private static readonly TimeSpan ConflictWindow = TimeSpan.FromHours(2);

    // Compares full date+time values, so a 23:00 booking conflicts with 00:30 the next day.
    // TimeOnly arithmetic wraps at midnight, which is why it isn't used here.
    private async Task<bool> HasConflictAsync(
        int tableId, DateOnly date, TimeOnly time, int? excludeReservationId)
    {
        var requested = date.ToDateTime(time);

        // The window is at most 2 hours, so only the previous, same and next day can clash.
        var from = date.AddDays(-1);
        var to = date.AddDays(1);

        var candidates = await _db.Reservations
            .Where(r => r.TableID == tableId
                && r.ReservationID != excludeReservationId
                && r.ReservationDate >= from
                && r.ReservationDate <= to
                && (r.Status == ReservationStatus.Confirmed
                    || r.Status == ReservationStatus.CheckedIn))
            .Select(r => new { r.ReservationDate, r.ReservationTime })
            .ToListAsync();

        return candidates.Any(r =>
            (r.ReservationDate.ToDateTime(r.ReservationTime) - requested).Duration() <= ConflictWindow);
    }

    // ---------------------------------------------------------------
    // MAPPING HELPERS
    // ---------------------------------------------------------------

    private static RestaurantTableDto MapTableToDto(RestaurantTable t) => new()
    {
        TableID = t.TableID,
        TableNumber = t.TableNumber,
        Section = t.Section,
        Status = t.Status.ToString()
    };

    private static CustomerDto MapCustomerToDto(Customer c) => new()
    {
        CustomerID = c.CustomerID,
        Name = c.Name,
        Email = c.Email,
        Phone = c.Phone,
        CreatedAt = c.CreatedAt
    };

    private static ReservationDto MapReservationToDto(Reservation r) => new()
    {
        ReservationID = r.ReservationID,
        CustomerID = r.CustomerID,
        CustomerName = r.Customer.Name,
        CustomerPhone = r.Customer.Phone,
        TableID = r.TableID,
        TableNumber = r.Table.TableNumber,
        Section = r.Table.Section,
        CreatedByStaffID = r.CreatedByStaffID,
        CreatedByStaffName = r.CreatedByStaff.Name,
        ReservationDate = r.ReservationDate,
        ReservationTime = r.ReservationTime,
        Status = r.Status.ToString(),
        ReservationFee = r.ReservationFee,
        CreatedAt = r.CreatedAt
    };
}