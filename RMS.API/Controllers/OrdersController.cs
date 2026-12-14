using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Authorization;
using RMS.API.Hubs;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using System.Security.Claims;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly IHubContext<KitchenHub> _kitchenHub;
    private readonly IHubContext<OrderHub> _orderHub;
    private readonly ILogger<OrdersController> _logger;
    private readonly IBusinessClock _clock;

    public OrdersController(
        IOrderService orderService,
        IHubContext<KitchenHub> kitchenHub,
        IHubContext<OrderHub> orderHub,
        ILogger<OrdersController> logger,
        IBusinessClock clock)
    {
        _clock = clock;
        _orderService = orderService;
        _kitchenHub = kitchenHub;
        _orderHub = orderHub;
        _logger = logger;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    // GET /api/orders/active?orderType=DineIn&tableId=1&date=2026-08-05
    [HttpGet("active")]
    [ProducesResponseType<List<OrderDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActive(
        [FromQuery] string? orderType,
        [FromQuery] int? tableId,
        [FromQuery] DateOnly? date)
    {
        var orders = await _orderService.GetActiveOrdersAsync(
            orderType, tableId, date);
        return Ok(orders);
    }

    // GET /api/orders/history?date=2026-08-05&status=Paid&search=INV-12
    [HttpGet("history")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<List<OrderHistoryItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetHistory(
        [FromQuery] DateOnly? date,
        [FromQuery] string? status,
        [FromQuery] string? search)
    {
        var normalized = string.IsNullOrWhiteSpace(status) ? "All"
            : new[] { "Paid", "Cancelled", "All" }
                .FirstOrDefault(s => s.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase));

        if (normalized == null)
            return BadRequest(new ErrorDto
            {
                Message = "status must be one of: Paid, Cancelled, All.",
                Code = "INVALID_PARAMETER"
            });

        var orders = await _orderService.GetOrderHistoryAsync(
            date ?? _clock.CurrentBusinessDate(), normalized, search);
        return Ok(orders);
    }

    // GET /api/orders/{id}
    [HttpGet("{id}")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var order = await _orderService.GetOrderByIdAsync(id);
        if (order == null) return NotFound();
        return Ok(order);
    }

    // GET /api/orders/table/{tableId}
    [HttpGet("table/{tableId}")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetActiveForTable(int tableId)
    {
        var order = await _orderService.GetActiveOrderForTableAsync(tableId);
        if (order == null)
            return NotFound(new { message = "No active order for this table." });
        return Ok(order);
    }

    // POST /api/orders/dinein
    [HttpPost("dinein")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateDineIn(CreateDineInOrderDto dto)
    {
        var (order, error) = await _orderService
            .CreateDineInOrderAsync(dto, GetStaffID(), User.IsInRole(RoleNames.Admin));

        if (error != null) return BadRequest(error);

        await _orderHub.Clients.All.TrySendAsync(_logger, "OrderCreated", order);
        if (dto.ReservationID.HasValue)
            await _orderHub.Clients.All.TrySendAsync(_logger, "ReservationsChanged", new { });

        return CreatedAtAction(nameof(GetById),
            new { id = order!.OrderID }, order);
    }

    // POST /api/reservations/{id}/order — here, not in ReservationsController, so a Waiter may call it.
    [HttpPost("~/api/reservations/{id}/order")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateForReservation(int id)
    {
        var (order, created, error) = await _orderService
            .CreateOrderForReservationAsync(id, GetStaffID());

        if (error != null)
            return error.Code == "NOT_FOUND" ? NotFound(error) : BadRequest(error);

        if (created)
        {
            await _orderHub.Clients.All.TrySendAsync(_logger, "OrderCreated", order);
            await _orderHub.Clients.All.TrySendAsync(_logger, "ReservationsChanged", new { });
        }

        return Ok(order);
    }

    // POST /api/orders/takeaway
    [HttpPost("takeaway")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateTakeaway(CreateTakeawayOrderDto dto)
    {
        var (order, error) = await _orderService
            .CreateTakeawayOrderAsync(dto, GetStaffID());

        if (error != null) return BadRequest(error);

        await _orderHub.Clients.All.TrySendAsync(_logger, "OrderCreated", order);

        return CreatedAtAction(nameof(GetById),
            new { id = order!.OrderID }, order);
    }

    // POST /api/orders/{id}/items
    [HttpPost("{id}/items")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AddItems(
        int id, List<AddOrderItemDto> items)
    {
        var (order, error) = await _orderService
            .AddItemsAsync(id, items, GetStaffID());

        if (error != null) return BadRequest(error);
        if (order == null) return NotFound();

        await _orderHub.Clients.All.TrySendAsync(_logger, "OrderItemsAdded", order);

        return Ok(order);
    }

    // POST /api/orders/price-preview   (same body as add-items; writes nothing)
    [HttpPost("price-preview")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [EnableRateLimiting("PricePreviewRateLimit")]
    [ProducesResponseType<PricePreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> PricePreview(List<AddOrderItemDto> items)
    {
        var (preview, error) = await _orderService.PreviewPriceAsync(items);
        return error != null ? BadRequest(error) : Ok(preview);
    }

    // PUT /api/orders/{id}/customer   { "customerID": 12 }  (null removes)
    [HttpPut("{id}/customer")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetCustomer(int id, SetOrderCustomerDto dto)
    {
        var (order, changed, error) = await _orderService.SetCustomerAsync(id, dto);

        if (error != null)
            return error.Code is "NOT_FOUND" or "CUSTOMER_NOT_FOUND" ? NotFound(error) : BadRequest(error);

        if (changed)
            await _orderHub.Clients.All.TrySendAsync(_logger, "OrderCustomerChanged", order);

        return Ok(order);
    }

    // PATCH /api/orders/{orderId}/items/{itemId}/void
    [HttpPatch("{orderId}/items/{itemId}/void")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<VoidItemResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VoidItem(
        int orderId, int itemId, VoidOrderItemDto dto)
    {
        var removedDiscounts = new List<string>();
        var (success, error) = await _orderService
            .VoidItemAsync(orderId, itemId, dto, GetStaffID(), removedDiscounts);

        if (error != null)
        {
            var code = error switch
            {
                var e when e == OrderService.CancelledMessage => "ORDER_CANCELLED",
                var e when e.Contains("already voided") => "ALREADY_VOIDED",
                var e when e.Contains("paid order") => "ORDER_ALREADY_PAID",
                var e when e.Contains("not found") => "NOT_FOUND",
                var e when e.Contains("exceeds the new order total") => "VOID_EXCEEDS_PAID_AMOUNT",
                _ => "VOID_ERROR"
            };
            return BadRequest(new ErrorDto { Message = error, Code = code });
        }

        var updatedOrder = await _orderService.GetOrderByIdAsync(orderId);
        if (updatedOrder != null)
            await _orderHub.Clients.All.TrySendAsync(_logger, "OrderItemVoided", updatedOrder);

        // Kitchen screens listen on KitchenHub. An item routed to two stations is on two tickets.
        // A separate event from TicketUpdated, which also drives the "order is ready" alerts.
        // The void is already committed: a failure here must not turn it into an error.
        try
        {
            foreach (var ticket in await _orderService.GetTicketsForOrderItemAsync(itemId))
            {
                await _kitchenHub.Clients
                    .Group(ticket.Station)
                    .TrySendAsync(_logger, "TicketItemVoided", ticket);
                // Tells a browser print station which item to put on a VOID slip.
                await _kitchenHub.Clients
                    .Group(ticket.Station)
                    .TrySendAsync(_logger, "TicketItemVoidedSlip", new { ticket, orderItemID = itemId });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kitchen screens were not told about voided order item {ItemId}.", itemId);
        }

        return Ok(new VoidItemResultDto
            { Message = "Item voided successfully.", RemovedDiscounts = removedDiscounts });
    }

    // POST /api/orders/{id}/cancel   { "reason": "..." }
    [HttpPost("{id}/cancel")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Cancel(int id, CancelOrderDto dto)
    {
        var (order, cancelledTickets, error) = await _orderService
            .CancelOrderAsync(id, dto, GetStaffID());

        if (error != null)
            return error.Code == "NOT_FOUND" ? NotFound(error) : BadRequest(error);

        // The cancel is already committed; a failed broadcast must not turn it into an error.
        await _orderHub.Clients.All.TrySendAsync(_logger, "OrderCancelled", order);

        foreach (var ticket in cancelledTickets)
        {
            await _kitchenHub.Clients
                .Group(ticket.Station)
                .TrySendAsync(_logger, "TicketUpdated", ticket);
        }

        return Ok(order);
    }

    // POST /api/orders/{id}/send-to-kitchen
    [HttpPost("{id}/send-to-kitchen")]
    [Authorize(Roles = RoleNames.AdminCashierWaiter)]
    [ProducesResponseType<SendToKitchenResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SendToKitchen(int id)
    {
        var (tickets, error) = await _orderService
            .SendToKitchenAsync(id, GetStaffID());

        if (error == OrderService.CancelledMessage)
            return BadRequest(new ErrorDto { Message = error, Code = "ORDER_CANCELLED" });
        if (error == OrderService.NoNewItemsMessage)
            return BadRequest(new ErrorDto { Message = error, Code = "NO_NEW_ITEMS" });
        if (error == OrderService.TakeawayPaymentRequiredMessage)
            return BadRequest(new ErrorDto { Message = error, Code = "TAKEAWAY_PAYMENT_REQUIRED" });
        if (error != null) return BadRequest(new { message = error });

        await _kitchenHub.SendNewTicketsAsync(_logger, tickets);

        return Ok(new
        {
            message = $"{tickets.Count} ticket(s) sent to kitchen.",
            tickets
        });
    }
}
