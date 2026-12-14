using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Printing;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;

namespace RMS.Application.Services;

public class OrderService : IOrderService
{
    private readonly RMSDbContext _db;
    private readonly IDailyOrderNumberService _dailyOrderNumberService;
    private readonly IDailyKOTNumberService _dailyKOTNumberService;
    private readonly IBillingCalculator _billing;
    private readonly IBusinessClock _clock;
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;

    public const string CancelledMessage = "This order has been cancelled.";
    public const string NoNewItemsMessage = "No new items to send to kitchen.";
    public const string TakeawayPaymentRequiredMessage =
        "Takeaway orders must be fully paid before sending to kitchen.";

    public OrderService(
        RMSDbContext db,
        IDailyOrderNumberService dailyOrderNumberService,
        IDailyKOTNumberService dailyKOTNumberService,
        IBillingCalculator billing,
        IBusinessClock clock,
        ISettingsService settings,
        IAuditService audit)
    {
        _db = db;
        _dailyOrderNumberService = dailyOrderNumberService;
        _dailyKOTNumberService = dailyKOTNumberService;
        _billing = billing;
        _clock = clock;
        _settings = settings;
        _audit = audit;
    }
    
    // The tax in force when the order is opened. With no active setting the order still gets a
    // snapshot ("No Tax", 0), so a tax configured later does not change it.
    private async Task<(decimal rate, string name)> GetTaxSnapshotAsync()
    {
        var active = await _db.TaxSettings.AsNoTracking().FirstOrDefaultAsync(ts => ts.IsActive);
        return active == null ? (0m, "No Tax") : (active.Rate, active.Name);
    }

    private static ErrorDto InvalidItem(string message) =>
        new() { Message = message, Code = "INVALID_ITEM" };

    // Takes an exclusive row lock on the order for the rest of the current transaction.
    // PaymentService takes the same lock. Returns false when the order does not exist.
    private async Task<bool> LockOrderAsync(int orderId)
    {
        var locked = await _db.Database
            .SqlQuery<int>($"SELECT OrderID AS Value FROM Orders WITH (UPDLOCK, ROWLOCK) WHERE OrderID = {orderId}")
            .ToListAsync();
        return locked.Count > 0;
    }

    // ---------------------------------------------------------------
    // GET
    // ---------------------------------------------------------------

    public async Task<OrderDto?> GetOrderByIdAsync(int id)
    {
        var order = await LoadOrderAsync(id);
        return order == null ? null : MapOrderToDto(order);
    }

    public async Task<OrderDto?> GetActiveOrderForTableAsync(int tableId)
    {
        var order = await _db.DineInOrders
            .Include(o => o.CreatedByStaff)
            .Include(o => o.Customer)
            .Include(o => o.Table)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.MenuItem)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Modifiers)
                    .ThenInclude(m => m.Modifier)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.KitchenTicketItems)
            .Include(o => o.KitchenTickets)
            .Include(o => o.Payments)
            .Where(o => o.TableID == tableId)
            .OrderByDescending(o => o.OrderDateTime)
            .FirstOrDefaultAsync(o => o.PaidAt == null && o.CancelledAt == null);

        return order == null ? null : MapOrderToDto(order, "DineIn");
    }

    // ---------------------------------------------------------------
    // CREATE
    // ---------------------------------------------------------------

    public async Task<(OrderDto? order, bool created, ErrorDto? error)> CreateOrderForReservationAsync(
        int reservationId, int staffID)
    {
        var reservation = await _db.Reservations.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReservationID == reservationId);
        if (reservation == null)
            return (null, false, new ErrorDto { Message = "Reservation not found.", Code = "NOT_FOUND" });

        var existing = await FindReservationOrderAsync(reservationId);
        if (existing == null)
        {
            var (order, error) = await CreateDineInOrderAsync(
                new CreateDineInOrderDto { TableID = reservation.TableID, ReservationID = reservationId },
                staffID);
            if (error == null) return (order, true, null);

            // A second tap that lost the race lands on the order the first one made.
            existing = await FindReservationOrderAsync(reservationId);
            if (existing == null) return (null, false, error);
        }

        if (existing.Value.paid)
            return (null, false, new ErrorDto
            {
                Message = "The order for this reservation is already paid.",
                Code = "RESERVATION_ORDER_PAID"
            });

        return (await GetOrderByIdAsync(existing.Value.orderId), false, null);
    }

    private async Task<(int orderId, bool paid)?> FindReservationOrderAsync(int reservationId)
    {
        var order = await _db.Orders.AsNoTracking()
            .Where(o => o.ReservationID == reservationId && o.CancelledAt == null)
            .Select(o => new { o.OrderID, o.PaidAt })
            .FirstOrDefaultAsync();
        return order == null ? null : (order.OrderID, order.PaidAt != null);
    }

    // A booking's own order must not land on top of another open order. A walk-in must not take
    // a table held for a booking, unless an Admin overrides (then the hold is returned for audit).
    private async Task<(ErrorDto? error, ReservationWindow.Hold? overridden)> CheckTableHoldAsync(
        RestaurantTable table, bool forReservation, bool adminOverride)
    {
        if (forReservation)
        {
            var busy = await _db.DineInOrders.AnyAsync(d =>
                d.TableID == table.TableID && d.PaidAt == null && d.CancelledAt == null);
            return (busy
                ? new ErrorDto
                {
                    Message = $"Table {table.TableNumber} still has an open order.",
                    Code = "TABLE_HAS_OPEN_ORDER"
                }
                : null, null);
        }

        var holds = await ReservationWindow.LoadByTableAsync(_db, _clock, table.TableID);
        if (!holds.TryGetValue(table.TableID, out var hold) || !hold.Blocks)
            return (null, null);

        if (adminOverride)
            return (null, hold);

        return (new ErrorDto
        {
            Message = hold.State == ReservationWindow.CheckedIn
                ? $"Table {table.TableNumber} is held for the checked-in {hold.Time:HH:mm} reservation."
                : $"Table {table.TableNumber} is reserved at {hold.Time:HH:mm}.",
            Code = "TABLE_RESERVED"
        }, null);
    }

    public async Task<(OrderDto? order, ErrorDto? error)> CreateDineInOrderAsync(
        CreateDineInOrderDto dto, int staffID, bool isAdmin = false)
    {
        var table = await _db.RestaurantTables.FindAsync(dto.TableID);
        if (table == null)
            return (null, new ErrorDto { Message = $"Table {dto.TableID} not found.", Code = "TABLE_NOT_FOUND" });

        var tableUnavailable = new ErrorDto
        {
            Message = $"Table {table.TableNumber} is not available.",
            Code = "TABLE_NOT_AVAILABLE"
        };

        var customerId = dto.CustomerID;

        // A ReservationID is only accepted when the reservation exists, is CheckedIn for this
        // table and has no other non-cancelled order; otherwise the order would be billed a
        // reservation fee it does not owe. A linked CheckedIn reservation already holds the
        // table as Occupied (check-in sets it), so that flow may use a non-Available table.
        bool linkedCheckedIn = false;
        if (dto.ReservationID.HasValue)
        {
            var notLinkable = await CheckReservationLinkableAsync(dto.ReservationID.Value, dto.TableID);
            if (notLinkable != null)
                return (null, notLinkable);
            linkedCheckedIn = true;

            // The booking says who the customer is, not the request.
            customerId = await _db.Reservations
                .Where(r => r.ReservationID == dto.ReservationID.Value)
                .Select(r => r.CustomerID)
                .FirstAsync();
        }

        if (!linkedCheckedIn && table.Status != TableStatus.Available)
            return (null, tableUnavailable);

        // Check customer exists if provided
        if (!linkedCheckedIn && customerId.HasValue)
        {
            var customer = await _db.Customers.FindAsync(customerId.Value);
            if (customer == null)
                return (null, new ErrorDto { Message = $"Customer {customerId} not found.", Code = "CUSTOMER_NOT_FOUND" });
        }

        // Checked here so a refused request does not use up a daily number, and again
        // inside the transaction.
        var (refusal, _) = await CheckTableHoldAsync(table, linkedCheckedIn, dto.OverrideReservation && isAdmin);
        if (refusal != null)
            return (null, refusal);

        var (dailyNumber, businessDate) = await _dailyOrderNumberService.GetNextAsync();
        var taxSnapshot = await GetTaxSnapshotAsync();

        var order = new DineInOrder
        {
            TableID = dto.TableID,
            CustomerID = customerId,
            ReservationID = dto.ReservationID,
            CreatedByStaffID = staffID,
            OrderDateTime = DateTime.UtcNow,
            TotalAmount = 0,
            DailyOrderNumber = dailyNumber,
            OrderBusinessDate = businessDate,
            TaxRate = taxSnapshot.rate,
            TaxName = taxSnapshot.name
        };

        // Claim the table and create the order as one atomic step. The claim is a single
        // conditional UPDATE (Status = Available), so two waiters can't both win the same
        // table. A linked CheckedIn reservation already holds the table as Occupied, so
        // that case marks it Occupied unconditionally (guarded by the open-order check above).
        // The daily number was allocated above in its own transaction; it can't be inside this one.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // Two requests for the same reservation can both pass the check above. Lock the
            // reservation row and check again, so only one of them creates the order.
            if (dto.ReservationID.HasValue)
            {
                await _db.Database
                    .SqlQuery<int>($"SELECT ReservationID AS Value FROM Reservations WITH (UPDLOCK, ROWLOCK) WHERE ReservationID = {dto.ReservationID.Value}")
                    .ToListAsync();

                var notLinkable = await CheckReservationLinkableAsync(dto.ReservationID.Value, dto.TableID);
                if (notLinkable != null)
                {
                    await tx.RollbackAsync();
                    return (null, notLinkable);
                }
            }

            var claimQuery = _db.RestaurantTables.Where(t => t.TableID == dto.TableID);
            if (!linkedCheckedIn)
                claimQuery = claimQuery.Where(t => t.Status == TableStatus.Available);

            var claimed = await claimQuery.ExecuteUpdateAsync(s =>
                s.SetProperty(t => t.Status, TableStatus.Occupied));

            if (claimed == 0)
            {
                await tx.RollbackAsync();
                return (null, tableUnavailable);
            }

            // The claim holds the table row until commit, so this answer cannot change under us.
            var (held, overridden) =
                await CheckTableHoldAsync(table, linkedCheckedIn, dto.OverrideReservation && isAdmin);
            if (held != null)
            {
                await tx.RollbackAsync();
                return (null, held);
            }
            if (overridden != null)
                _audit.Record(new AuditEntry(AuditActions.ReservationBlockOverridden, "RestaurantTable",
                    table.TableID,
                    $"Started an order on table {table.TableNumber}, held for a {overridden.Time:HH:mm} reservation")
                {
                    Details = AuditEntry.D(("reservationId", overridden.ReservationID),
                        ("reservationDate", overridden.Date.ToString("yyyy-MM-dd")),
                        ("state", overridden.State))
                });

            _db.DineInOrders.Add(order);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException ex) when (dto.ReservationID.HasValue && SqlErrors.IsUniqueViolation(ex))
        {
            await tx.RollbackAsync();
            return (null, new ErrorDto
            {
                Message = "The reservation already has an order.",
                Code = "RESERVATION_NOT_LINKABLE"
            });
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return (await GetOrderByIdAsync(order.OrderID), null);
    }

    public async Task<(OrderDto? order, ErrorDto? error)> CreateTakeawayOrderAsync(
        CreateTakeawayOrderDto dto, int staffID)
    {
        if (dto.CustomerID.HasValue)
        {
            var customer = await _db.Customers.FindAsync(dto.CustomerID.Value);
            if (customer == null)
                return (null, new ErrorDto { Message = $"Customer {dto.CustomerID} not found.", Code = "CUSTOMER_NOT_FOUND" });
        }
        var (dailyNumber, businessDate) = await _dailyOrderNumberService.GetNextAsync();
        var taxSnapshot = await GetTaxSnapshotAsync();

        var order = new TakeawayOrder
        {
            CustomerID = dto.CustomerID,
            CreatedByStaffID = staffID,
            OrderDateTime = DateTime.UtcNow,
            TotalAmount = 0,
            DailyOrderNumber = dailyNumber,
            OrderBusinessDate = businessDate,
            TaxRate = taxSnapshot.rate,
            TaxName = taxSnapshot.name
        };

        _db.TakeawayOrders.Add(order);
        await _db.SaveChangesAsync();

        return (await GetOrderByIdAsync(order.OrderID), null);
    }

    // ---------------------------------------------------------------
    // ADD ITEMS
    // ---------------------------------------------------------------

    public async Task<(OrderDto? order, ErrorDto? error)> AddItemsAsync(
        int orderId, List<AddOrderItemDto> items, int staffID)
    {
        // Lock first, then read: a payment that closes the order cannot slip in between.
        // Returning without a commit rolls the transaction back when it is disposed.
        await using var tx = await _db.Database.BeginTransactionAsync();

        if (!await LockOrderAsync(orderId))
            return (null, InvalidItem("Order not found."));

        _db.ChangeTracker.Clear();
        var order = await LoadOrderAsync(orderId);
        if (order == null)
            return (null, InvalidItem("Order not found."));

        if (order.CancelledAt != null)
            return (null, new ErrorDto { Message = CancelledMessage, Code = "ORDER_CANCELLED" });

        if (order.PaidAt != null)
            return (null, new ErrorDto { Message = "Cannot add items to a fully-paid order.", Code = "ORDER_ALREADY_PAID" });

        // Phase 1: validate everything before touching the database.
        var (built, invalid) = await BuildItemsAsync(items);
        if (invalid != null) return (null, invalid);

        // Phase 2: all inputs are valid — add everything and save once.
        foreach (var orderItem in built)
        {
            orderItem.OrderID = orderId;
            _db.OrderItems.Add(orderItem);
        }

        await _db.SaveChangesAsync();
        await RecalculateTotalAsync(orderId);
        await _billing.RecalculateDiscountsAsync(orderId);
        await tx.CommitAsync();

        return (await GetOrderByIdAsync(orderId), null);
    }

    // Checks the requested items and prices them from the menu. Nothing is added to the context:
    // adding items and the price preview both use this, so they cannot price differently.
    private async Task<(List<OrderItem> items, ErrorDto? error)> BuildItemsAsync(List<AddOrderItemDto> items)
    {
        var built = new List<OrderItem>();
        (List<OrderItem>, ErrorDto?) Fail(string message) => (new(), InvalidItem(message));

        foreach (var itemDto in items)
        {
            if (itemDto.Quantity <= 0)
                return Fail($"Quantity must be greater than 0 for menu item {itemDto.MenuItemID}.");

            var menuItem = await _db.MenuItems.FindAsync(itemDto.MenuItemID);
            if (menuItem == null)
                return Fail($"Menu item {itemDto.MenuItemID} not found.");
            if (!menuItem.IsAvailable)
                return Fail($"'{menuItem.Name}' is currently unavailable.");

            var orderItem = new OrderItem
            {
                MenuItemID = itemDto.MenuItemID,
                Quantity = itemDto.Quantity,
                UnitPrice = menuItem.Price,
                SpecialInstructions = itemDto.SpecialInstructions,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var modDto in itemDto.Modifiers)
            {
                if (modDto.Quantity <= 0)
                    return Fail($"Modifier quantity must be greater than 0 on '{menuItem.Name}'.");

                var modifier = await _db.Modifiers.FindAsync(modDto.ModifierID);
                if (modifier == null)
                    return Fail($"Modifier {modDto.ModifierID} not found on '{menuItem.Name}'.");

                var allowed = await _db.MenuItemModifiers
                    .AnyAsync(m => m.MenuItemID == itemDto.MenuItemID
                               && m.ModifierID == modDto.ModifierID);
                if (!allowed)
                    return Fail($"Modifier '{modifier.Name}' is not allowed on '{menuItem.Name}'.");

                orderItem.Modifiers.Add(new OrderItemModifier
                {
                    ModifierID = modDto.ModifierID,
                    Quantity = modDto.Quantity,
                    PriceAtOrder = modifier.ExtraPrice
                });
            }

            built.Add(orderItem);
        }

        return (built, null);
    }

    // ---------------------------------------------------------------
    // PRICE PREVIEW — read-only amounts for a cart that is not saved yet
    // ---------------------------------------------------------------

    public const int MaxPreviewLines = 100;

    public async Task<(PricePreviewDto? preview, ErrorDto? error)> PreviewPriceAsync(List<AddOrderItemDto> items)
    {
        if (items.Count > MaxPreviewLines)
            return (null, InvalidItem($"At most {MaxPreviewLines} lines can be priced at once."));

        var (built, invalid) = await BuildItemsAsync(items);
        if (invalid != null) return (null, invalid);

        var lines = built.Select(i => new PricePreviewLineDto
        {
            MenuItemID = i.MenuItemID,
            LineTotal = BillingCalculator.LineTotal(i)
        }).ToList();

        return (new PricePreviewDto { Lines = lines, Subtotal = lines.Sum(l => l.LineTotal) }, null);
    }

    // ---------------------------------------------------------------
    // CUSTOMER — attach, change or remove on an unpaid order
    // ---------------------------------------------------------------

    public async Task<(OrderDto? order, bool changed, ErrorDto? error)> SetCustomerAsync(
        int orderId, SetOrderCustomerDto dto)
    {
        static (OrderDto?, bool, ErrorDto?) Fail(string code, string message) =>
            (null, false, new ErrorDto { Code = code, Message = message });

        // Lock first, then read: a payment that closes the order cannot slip in between.
        await using var tx = await _db.Database.BeginTransactionAsync();
        if (!await LockOrderAsync(orderId)) return Fail("NOT_FOUND", "Order not found.");

        _db.ChangeTracker.Clear();
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.OrderID == orderId);
        if (order == null) return Fail("NOT_FOUND", "Order not found.");
        if (order.CancelledAt != null) return Fail("ORDER_CANCELLED", CancelledMessage);
        if (order.PaidAt != null)
            return Fail("ORDER_ALREADY_PAID", "The customer of a fully-paid order cannot be changed.");

        var previous = order.CustomerID;
        var changed = previous != dto.CustomerID;
        if (changed)
        {
            if (dto.CustomerID.HasValue
                && !await _db.Customers.AnyAsync(c => c.CustomerID == dto.CustomerID.Value))
                return Fail("CUSTOMER_NOT_FOUND", "Customer not found.");

            order.CustomerID = dto.CustomerID;

            var verb = previous == null ? "attached to" : dto.CustomerID == null ? "removed from" : "changed on";
            // IDs only: customer names and phone numbers do not go into the audit log.
            _audit.Record(new AuditEntry(AuditActions.OrderCustomerChanged, "Order", orderId,
                $"Customer {verb} order #{orderId}")
            {
                Details = AuditEntry.D(("previousCustomerId", previous), ("customerId", dto.CustomerID)),
                CorrelationType = "Order", CorrelationId = orderId
            });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        _db.ChangeTracker.Clear();
        return (await GetOrderByIdAsync(orderId), changed, null);
    }

    // ---------------------------------------------------------------
    // VOID ITEM
    // ---------------------------------------------------------------

    public async Task<(bool success, string? error)> VoidItemAsync(
        int orderId, int orderItemId, VoidOrderItemDto dto, int staffID,
        List<string>? removedDiscounts = null)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // Lock first, then read: a payment that closes the order cannot slip in between.
            if (!await LockOrderAsync(orderId))
                return (false, "Order item not found.");

            _db.ChangeTracker.Clear();
            var item = await _db.OrderItems
                .Include(oi => oi.KitchenTicketItems)
                    .ThenInclude(kti => kti.KitchenTicket)
                .Include(oi => oi.Modifiers)
                .Include(oi => oi.ItemDiscounts)
                .Include(oi => oi.Order)
                .Include(oi => oi.MenuItem)
                .FirstOrDefaultAsync(oi => oi.OrderItemID == orderItemId
                                        && oi.OrderID == orderId);

            if (item == null)
                return (false, "Order item not found.");

            if (item.Order.CancelledAt != null)
                return (false, CancelledMessage);

            if (item.Order.PaidAt != null)
                return (false, "Cannot void an item on a fully-paid order.");

            if (item.IsVoided)
                return (false, "Item is already voided.");

            if (!item.KitchenTicketItems.Any())
            {
                // Not yet sent to kitchen — hard delete.
                // Must remove FK children first (Restrict behaviour).
                _db.OrderItemModifiers.RemoveRange(item.Modifiers);
                _db.OrderItemDiscounts.RemoveRange(item.ItemDiscounts);
                _db.OrderItems.Remove(item);
            }
            else
            {
                // Already sent — soft void so kitchen sees the cancellation.
                item.IsVoided = true;
                item.VoidedByStaffID = staffID;
                item.VoidReason = dto.Reason;
                item.VoidedAt = DateTime.UtcNow;

                // Saved (or rolled back) with the void itself.
                await PrintQueue.AddVoidSlipsAsync(_db, orderItemId,
                    item.KitchenTicketItems.Select(kti => kti.KitchenTicket), staffID);
            }

            // Tier A: recorded with the void in the same save/transaction (after the Clear() above).
            _audit.Record(new AuditEntry(AuditActions.OrderItemVoided, "OrderItem", orderItemId,
                $"Voided {item.Quantity} x {item.MenuItem.Name} on order #{orderId}" +
                (string.IsNullOrWhiteSpace(dto.Reason) ? "" : $": {dto.Reason.Trim()}"))
            {
                Details = AuditEntry.D(
                    ("item", item.MenuItem.Name), ("quantity", item.Quantity),
                    ("unitPrice", item.UnitPrice), ("reason", dto.Reason?.Trim()),
                    ("sentToKitchen", item.KitchenTicketItems.Any())),
                CorrelationType = "Order",
                CorrelationId = orderId
            });
            await _db.SaveChangesAsync();
            await RecalculateTotalAsync(orderId);
            // Fewer items: take off what the order no longer qualifies for, then redo the amounts.
            var removed = await _billing.RemoveIneligibleDiscountsAsync(orderId);
            DiscountAudit.RecordRemoved(_audit, orderId, removed, "void");
            await _db.SaveChangesAsync();
            removedDiscounts?.AddRange(removed.Select(r => r.ToString()));

            await _billing.RecalculateDiscountsAsync(orderId);

            // Overpay guard: voiding reduces GrandTotal.
            // If the customer already paid more than the new total, reject.
            var totals = await _billing.CalculateAsync(orderId);
            if (totals != null && totals.PaidSoFar > totals.GrandTotal)
            {
                await tx.RollbackAsync();
                return (false,
                    "Cannot void item: the amount already paid exceeds the new order total.");
            }

            await tx.CommitAsync();
            return (true, null);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ---------------------------------------------------------------
    // SEND TO KITCHEN — the most complex method in the system
    // ---------------------------------------------------------------

    public async Task<(List<KitchenTicketDto> tickets, string? error)> SendToKitchenAsync(
        int orderId, int staffID)
    {
        var ticketsByStation = new Dictionary<Station, KitchenTicket>();

        // PrintOnly: tickets are printed at the station, so they skip the KDS workflow.
        var settings = await _settings.GetCurrentAsync();
        var initialStatus = settings.KitchenMode == KitchenMode.PrintOnly
            ? KotStatus.Printed
            : KotStatus.New;

        // One transaction: the order lock, the KOT numbers, the tickets and their item links
        // are saved together or not at all. A second concurrent call waits on the lock and
        // then sees the items as already sent.
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            if (!await LockOrderAsync(orderId))
            {
                await tx.RollbackAsync();
                return (new(), "Order not found.");
            }

            _db.ChangeTracker.Clear();
            var order = await LoadOrderAsync(orderId);
            if (order == null)
            {
                await tx.RollbackAsync();
                return (new(), "Order not found.");
            }

            if (order.CancelledAt != null)
            {
                await tx.RollbackAsync();
                return (new(), CancelledMessage);
            }

            // TAKEAWAY RULE: order must be fully paid before KOT is created
            bool isTakeaway = order is TakeawayOrder;
            if (isTakeaway && order.PaidAt == null)
            {
                await tx.RollbackAsync();
                return (new(), TakeawayPaymentRequiredMessage);
            }

            // Only pick up unvoided items that have NOT yet been sent to kitchen
            var unsentItems = order.OrderItems
                .Where(oi => !oi.IsVoided && !oi.KitchenTicketItems.Any())
                .ToList();

            if (!unsentItems.Any())
            {
                await tx.RollbackAsync();
                return (new(), NoNewItemsMessage);
            }

            // An item goes to its MenuItem.Station AND any modifier stations that differ.
            // Links are de-duplicated by (station, item), so an item with several modifiers
            // routed to the same other station gets one link on that station's ticket.
            var linkSet = new HashSet<(Station Station, int OrderItemID)>();
            var links = new List<(Station Station, OrderItem Item)>();
            foreach (var item in unsentItems)
            {
                var stations = new List<Station> { item.MenuItem.Station };
                stations.AddRange(item.Modifiers.Select(m => m.Modifier.Station));

                foreach (var station in stations)
                    if (linkSet.Add((station, item.OrderItemID)))
                        links.Add((station, item));
            }

            // One KitchenTicket per station — each gets its own DailyKOTNumber from the
            // station-specific counter (allocated inside this transaction).
            foreach (var station in links.Select(l => l.Station).Distinct())
            {
                var (dailyKOTNumber, kotBusinessDate) =
                    await _dailyKOTNumberService.GetNextAsync(station.ToString());

                var ticket = new KitchenTicket
                {
                    OrderID = orderId,
                    Station = station,
                    Status = initialStatus,
                    SentAt = DateTime.UtcNow,
                    DailyKOTNumber = dailyKOTNumber,
                    KOTBusinessDate = kotBusinessDate
                };
                _db.KitchenTickets.Add(ticket);
                ticketsByStation[station] = ticket;
            }

            foreach (var (station, item) in links)
            {
                ticketsByStation[station].Items.Add(new KitchenTicketItem
                {
                    OrderItemID = item.OrderItemID
                });
            }

            // Server printing: the jobs are saved with the tickets, or not at all.
            PrintQueue.AddKitchenTickets(_db, settings, ticketsByStation.Values, staffID);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        // Return the newly created tickets as DTOs (caller will broadcast via SignalR)
        var result = new List<KitchenTicketDto>();
        foreach (var ticket in ticketsByStation.Values)
        {
            var loaded = await LoadTicketAsync(ticket.KOTID);
            if (loaded != null) result.Add(loaded);
        }

        return (result, null);
    }

    // ---------------------------------------------------------------
    // PRIVATE HELPERS
    // ---------------------------------------------------------------

    // Returns null when the reservation may be linked to a new order on this table.
    private async Task<ErrorDto?> CheckReservationLinkableAsync(int reservationId, int tableId)
    {
        var res = await _db.Reservations.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReservationID == reservationId);

        string? problem = null;
        if (res == null)
            problem = $"Reservation {reservationId} not found.";
        else if (res.Status != ReservationStatus.CheckedIn)
            return new ErrorDto
            {
                Message = "The reservation is not checked in.",
                Code = "RESERVATION_NOT_CHECKED_IN"
            };
        else if (res.TableID != tableId)
            problem = "The reservation is for a different table.";
        else if (await _db.Orders.AnyAsync(o =>
                     o.ReservationID == reservationId && o.CancelledAt == null))
            problem = "The reservation already has an order.";

        return problem == null
            ? null
            : new ErrorDto { Message = problem, Code = "RESERVATION_NOT_LINKABLE" };
    }

    private async Task RecalculateTotalAsync(int orderId)
    {
        var items = await _db.OrderItems
            .Include(oi => oi.Modifiers)
            .Where(oi => oi.OrderID == orderId && !oi.IsVoided)
            .ToListAsync();

        var total = items.Sum(BillingCalculator.LineTotal);

        var order = await _db.Orders.FindAsync(orderId);
        if (order != null)
        {
            order.TotalAmount = total;
            await _db.SaveChangesAsync();
        }
    }

    private async Task<Order?> LoadOrderAsync(int id)
    {
        return await _db.Orders
            .Include(o => o.CreatedByStaff)
            .Include(o => o.Customer)
            .Include(o => (o as DineInOrder)!.Table)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.MenuItem)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Modifiers)
                    .ThenInclude(m => m.Modifier)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.KitchenTicketItems)
            .Include(o => o.KitchenTickets)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.OrderID == id);
    }

    internal async Task<KitchenTicketDto?> LoadTicketAsync(int kotId)
    {
        var ticket = await _db.KitchenTickets
            .Include(kt => kt.Order)
                .ThenInclude(o => (o as DineInOrder)!.Table)
            .Include(kt => kt.AcceptedByStaff)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.MenuItem)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.Modifiers)
                        .ThenInclude(m => m.Modifier)
            .FirstOrDefaultAsync(kt => kt.KOTID == kotId);

        return ticket == null ? null : MapTicketToDto(ticket);
    }

    private static OrderDto MapOrderToDto(Order order, string? typeOverride = null)
    {
        string orderType = typeOverride ?? (order is DineInOrder ? "DineIn" : "Takeaway");
        string? tableNumber = order is DineInOrder din ? din.Table?.TableNumber : null;

        return new OrderDto
        {
            OrderID = order.OrderID,
            DailyOrderNumber = order.DailyOrderNumber,      // NEW
            OrderBusinessDate = order.OrderBusinessDate,    // NEW
            OrderType = orderType,
            TableNumber = tableNumber,
            CustomerID = order.CustomerID,
            CustomerName = order.Customer?.Name,
            CreatedByStaffID = order.CreatedByStaffID,
            CreatedByStaffName = order.CreatedByStaff.Name,
            OrderDateTime = order.OrderDateTime,
            TotalAmount = order.TotalAmount,
            IsPaid = order.PaidAt != null,
            IsCancelled = order.CancelledAt != null,
            CancelReason = order.CancelReason,
            InvoiceNumber = string.IsNullOrEmpty(order.InvoiceNumber) ? null : order.InvoiceNumber,
            PaidAt = order.PaidAt,
            AmountPaid = order.Payments
                .Where(p => p.PaymentStatus == PaymentStatus.Completed
                         || p.PaymentStatus == PaymentStatus.Refunded)
                .Sum(p => p.Amount),
            Items = order.OrderItems
                .OrderBy(oi => oi.CreatedAt)
                .Select(oi => new OrderItemDto
                {
                    OrderItemID = oi.OrderItemID,
                    MenuItemID = oi.MenuItemID,
                    MenuItemName = oi.MenuItem.Name,
                    Station = oi.MenuItem.Station.ToString(),
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    LineTotal = oi.IsVoided ? 0m : BillingCalculator.LineTotal(oi),
                    SpecialInstructions = oi.SpecialInstructions,
                    CreatedAt = oi.CreatedAt,
                    IsVoided = oi.IsVoided,
                    VoidReason = oi.VoidReason,
                    SentToKitchen = oi.KitchenTicketItems.Any(),
                    Modifiers = oi.Modifiers.Select(m => new OrderItemModifierDto
                    {
                        ModifierID = m.ModifierID,
                        ModifierName = m.Modifier.Name,
                        Station = m.Modifier.Station.ToString(),
                        Quantity = m.Quantity,
                        PriceAtOrder = m.PriceAtOrder
                    }).ToList()
                }).ToList(),
            KitchenTickets = order.KitchenTickets
                .OrderBy(kt => kt.SentAt)
                .Select(kt => new KitchenTicketSummaryDto
                {
                    KOTID = kt.KOTID,
                    Station = kt.Station.ToString(),
                    Status = kt.Status.ToString(),
                    SentAt = kt.SentAt
                }).ToList()
        };
    }

    internal static KitchenTicketDto MapTicketToDto(KitchenTicket ticket)
    {
        string orderType = ticket.Order is DineInOrder ? "DineIn" : "Takeaway";
        string? tableNumber = ticket.Order is DineInOrder din
            ? din.Table?.TableNumber : null;

        return new KitchenTicketDto
        {
            KOTID = ticket.KOTID,
            DailyKOTNumber = ticket.DailyKOTNumber,     // NEW
            KOTBusinessDate = ticket.KOTBusinessDate,   // NEW
            OrderID = ticket.OrderID,
            DailyOrderNumber = ticket.Order.DailyOrderNumber,
            OrderType = orderType,
            TableNumber = tableNumber,
            Station = ticket.Station.ToString(),
            Status = ticket.Status.ToString(),
            SentAt = ticket.SentAt,
            AcceptedAt = ticket.AcceptedAt,
            ReadyAt = ticket.ReadyAt,
            AcceptedByStaffName = ticket.AcceptedByStaff?.Name,
            Items = ticket.Items.Select(kti => new KitchenTicketItemDto
            {
                OrderItemID = kti.OrderItemID,
                MenuItemName = kti.OrderItem.MenuItem.Name,
                Quantity = kti.OrderItem.Quantity,
                SpecialInstructions = kti.OrderItem.SpecialInstructions,
                IsVoided = kti.OrderItem.IsVoided,
                VoidedAt = kti.OrderItem.VoidedAt,
                Modifiers = kti.OrderItem.Modifiers
                    .Select(m => $"{m.Modifier.Name} x{m.Quantity}")
                    .ToList()
            }).ToList()
        };
    }

    public async Task<List<KitchenTicketDto>> GetTicketsForOrderItemAsync(int orderItemId)
    {
        var kotIds = await _db.KitchenTickets
            .Where(kt => kt.Items.Any(i => i.OrderItemID == orderItemId))
            .Select(kt => kt.KOTID)
            .ToListAsync();

        var tickets = new List<KitchenTicketDto>();
        foreach (var kotId in kotIds)
        {
            var loaded = await LoadTicketAsync(kotId);
            if (loaded != null) tickets.Add(loaded);
        }

        return tickets;
    }

    // ---------------------------------------------------------------
    // CANCEL ORDER
    // ---------------------------------------------------------------

    public async Task<(OrderDto? order, List<KitchenTicketDto> cancelledTickets, ErrorDto? error)> CancelOrderAsync(
        int orderId, CancelOrderDto dto, int staffID)
    {
        // The reason is optional; blank is stored as null.
        var reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim();
        if (reason?.Length > 500)
            return (null, new(), new ErrorDto
            {
                Message = "The cancellation reason must be 500 characters or fewer.",
                Code = "REASON_TOO_LONG"
            });

        var cancelledKotIds = new List<int>();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            // Lock first: the payment path takes the same lock, so a payment and a cancel
            // on one order cannot both pass their checks.
            var locked = await _db.Database
                .SqlQuery<int>($"SELECT OrderID AS Value FROM Orders WITH (UPDLOCK, ROWLOCK) WHERE OrderID = {orderId}")
                .ToListAsync();
            if (locked.Count == 0)
            {
                await tx.RollbackAsync();
                return (null, new(), new ErrorDto { Message = "Order not found.", Code = "NOT_FOUND" });
            }

            // Read only after the lock is held, so no copy loaded earlier is used.
            _db.ChangeTracker.Clear();
            var order = await _db.Orders
                .Include(o => o.KitchenTickets)
                .Include(o => o.Payments)
                .FirstAsync(o => o.OrderID == orderId);

            if (order.CancelledAt != null)
            {
                await tx.RollbackAsync();
                return (null, new(), new ErrorDto { Message = CancelledMessage, Code = "ORDER_CANCELLED" });
            }

            var hasPayments = order.PaidAt != null || order.Payments.Any(p =>
                p.PaymentStatus == PaymentStatus.Completed
                || p.PaymentStatus == PaymentStatus.Refunded);
            if (hasPayments)
            {
                await tx.RollbackAsync();
                return (null, new(), new ErrorDto
                {
                    Message = "This order has payments and cannot be cancelled.",
                    Code = "ORDER_HAS_PAYMENTS"
                });
            }

            order.CancelledAt = DateTime.UtcNow;
            order.CancelledByStaffID = staffID;
            order.CancelReason = reason;

            // Tickets already Ready have been prepared; leave them as they are.
            foreach (var ticket in order.KitchenTickets.Where(kt =>
                         kt.Status != KotStatus.Ready && kt.Status != KotStatus.Cancelled))
            {
                ticket.Status = KotStatus.Cancelled;
                cancelledKotIds.Add(ticket.KOTID);
            }

            // Free the table when no other active order is on it. Nothing was served or paid,
            // so it does not go through Cleaning.
            if (order is DineInOrder dineIn)
            {
                // Lock the table row first, so two cancels on one table cannot each see the
                // other order as still active and both leave the table Occupied.
                await _db.Database
                    .SqlQuery<int>($"SELECT TableID AS Value FROM RestaurantTables WITH (UPDLOCK, ROWLOCK) WHERE TableID = {dineIn.TableID}")
                    .ToListAsync();

                // This order is excluded by id: its cancellation is not saved yet.
                var hasOtherActiveOrder = await _db.DineInOrders.AnyAsync(d =>
                    d.TableID == dineIn.TableID && d.OrderID != orderId
                    && d.PaidAt == null && d.CancelledAt == null);

                var table = await _db.RestaurantTables.FindAsync(dineIn.TableID);
                if (table != null && !hasOtherActiveOrder)
                    table.Status = TableStatus.Available;
            }

            // Tier A: recorded with the cancellation in the same save/transaction.
            _audit.Record(new AuditEntry(AuditActions.OrderCancelled, "Order", orderId,
                reason == null ? $"Cancelled order #{orderId}" : $"Cancelled order #{orderId}: {reason}")
            {
                Details = AuditEntry.D(("reason", reason), ("total", order.TotalAmount)),
                CorrelationType = "Order",
                CorrelationId = orderId
            });
            // Server printing: cancellation slips (or dropping unprinted jobs) commit with the cancel.
            await PrintQueue.HandleCancelledTicketsAsync(_db,
                order.KitchenTickets.Where(kt => cancelledKotIds.Contains(kt.KOTID)), staffID);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        var updated = await GetOrderByIdAsync(orderId);

        var cancelledTickets = new List<KitchenTicketDto>();
        foreach (var kotId in cancelledKotIds)
        {
            var loaded = await LoadTicketAsync(kotId);
            if (loaded != null) cancelledTickets.Add(loaded);
        }

        return (updated, cancelledTickets, null);
    }

    public async Task<List<OrderDto>> GetActiveOrdersAsync(
    string? orderType, int? tableId, DateOnly? date)
    {
        var query = _db.Orders
            .Include(o => o.CreatedByStaff)
            .Include(o => o.Customer)
            .Include(o => (o as DineInOrder)!.Table)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.MenuItem)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.Modifiers)
                    .ThenInclude(m => m.Modifier)
            .Include(o => o.OrderItems)
                .ThenInclude(oi => oi.KitchenTicketItems)
            .Include(o => o.KitchenTickets)
            .Include(o => o.Payments)
            .Where(o => o.PaidAt == null && o.CancelledAt == null);

        if (!string.IsNullOrEmpty(orderType))
        {
            if (orderType.Equals("DineIn", StringComparison.OrdinalIgnoreCase))
                query = query.Where(o => o is DineInOrder);
            else if (orderType.Equals("Takeaway", StringComparison.OrdinalIgnoreCase))
                query = query.Where(o => o is TakeawayOrder);
        }

        if (tableId.HasValue)
            query = query.Where(o => (o as DineInOrder)!.TableID == tableId.Value);

        if (date.HasValue)
        {
            var (start, endExclusive) = _clock.ToUtcRange(date.Value, date.Value);
            // EF cannot translate TimeZoneInfo — filter to the UTC range first,
            // then let the caller (or grouping) map to business date in memory.
            query = query.Where(o => o.OrderDateTime >= start && o.OrderDateTime < endExclusive);
        }

        var orders = await query
            .OrderByDescending(o => o.OrderDateTime)
            .ToListAsync();

        return orders.Select(o => MapOrderToDto(o)).ToList();
    }

    public async Task<List<OrderHistoryItemDto>> GetOrderHistoryAsync(
        DateOnly date, string status, string? search)
    {
        var (start, endExclusive) = _clock.ToUtcRange(date, date);

        var includePaid = status != "Cancelled";
        var includeCancelled = status != "Paid";

        var query = _db.Orders.AsNoTracking().Where(o =>
            (includePaid && o.PaidAt != null && o.PaidAt >= start && o.PaidAt < endExclusive) ||
            (includeCancelled && o.PaidAt == null && o.CancelledAt != null
                && o.CancelledAt >= start && o.CancelledAt < endExclusive));

        search = search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var hasNumber = int.TryParse(search, out var dailyNumber);
            query = query.Where(o =>
                o.InvoiceNumber.Contains(search)
                || (hasNumber && o.DailyOrderNumber == dailyNumber)
                || (o is DineInOrder && ((DineInOrder)o).Table.TableNumber == search));
        }

        var rows = await query
            .Select(o => new
            {
                o.OrderID,
                o.DailyOrderNumber,
                o.OrderBusinessDate,
                IsDineIn = o is DineInOrder,
                TableNumber = o is DineInOrder ? ((DineInOrder)o).Table.TableNumber : null,
                CustomerName = o.Customer != null ? o.Customer.Name : null,
                o.InvoiceNumber,
                o.TotalAmount,
                o.PaidAt,
                o.CancelledAt,
                AmountPaid = o.Payments
                    .Where(p => p.PaymentStatus == PaymentStatus.Completed
                             || p.PaymentStatus == PaymentStatus.Refunded)
                    .Sum(p => (decimal?)p.Amount) ?? 0m,
                TotalRefunded = _db.Refunds
                    .Where(r => r.Payment.OrderID == o.OrderID)
                    .Sum(r => (decimal?)r.Amount) ?? 0m
            })
            .OrderByDescending(o => o.PaidAt ?? o.CancelledAt)
            .ThenByDescending(o => o.OrderID)
            .Take(200)
            .ToListAsync();

        return rows.Select(o => new OrderHistoryItemDto
        {
            OrderID = o.OrderID,
            DailyOrderNumber = o.DailyOrderNumber,
            OrderBusinessDate = o.OrderBusinessDate,
            OrderType = o.IsDineIn ? "DineIn" : "Takeaway",
            TableNumber = o.TableNumber,
            CustomerName = o.CustomerName,
            InvoiceNumber = string.IsNullOrEmpty(o.InvoiceNumber) ? null : o.InvoiceNumber,
            Status = o.PaidAt != null ? "Paid" : "Cancelled",
            GrandTotal = o.TotalAmount,
            AmountPaid = o.AmountPaid,
            TotalRefunded = o.TotalRefunded,
            PaidAt = o.PaidAt,
            CancelledAt = o.CancelledAt
        }).ToList();
    }
}