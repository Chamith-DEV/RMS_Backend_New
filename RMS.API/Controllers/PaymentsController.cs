using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RMS.API.Authorization;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using RMS.API.Hubs;

namespace RMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _paymentService;
    private readonly IHubContext<OrderHub> _orderHub;
    private readonly IHubContext<KitchenHub> _kitchenHub;
    private readonly IOrderService _orderService;
    private readonly ILogger<PaymentsController> _logger;

    public PaymentsController(
        IPaymentService paymentService,
        IHubContext<OrderHub> orderHub,
        IHubContext<KitchenHub> kitchenHub,
        IOrderService orderService,
        ILogger<PaymentsController> logger)
    {
        _paymentService = paymentService;
        _orderHub = orderHub;
        _kitchenHub = kitchenHub;
        _orderService = orderService;
        _logger = logger;
    }

    private int GetStaffID() =>
        int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    private string? GetRole() => User.FindFirst(ClaimTypes.Role)?.Value;

    private static bool IsShiftRequired(string error) =>
        error == PaymentService.ShiftRequiredMessage;

    // code is set only for the payment-amount rules (PAYMENT_AMOUNT_TOO_LOW, PAYMENT_AMOUNT_INVALID,
    // PAYMENT_EXCEEDS_REMAINING); every other error keeps its existing response.
    private IActionResult PaymentError(string error, string? code = null) =>
        code != null
            ? BadRequest(new ErrorDto { Message = error, Code = code })
        : error == PaymentService.ConflictMessage
            ? Conflict(new ErrorDto { Message = error, Code = "PAYMENT_CONFLICT" })
            : error == OrderService.CancelledMessage
                ? BadRequest(new ErrorDto { Message = error, Code = "ORDER_CANCELLED" })
                : BadRequest(IsShiftRequired(error)
                    ? new ErrorDto { Message = error, Code = "SHIFT_REQUIRED" }
                    : new { message = error });

    // GET /api/payments/order/5/bill
    [HttpGet("order/{orderId}/bill")]
    [ProducesResponseType<BillPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetBill(int orderId)
    {
        var (bill, error) = await _paymentService.GetBillPreviewAsync(orderId);
        if (error != null) return BadRequest(new { message = error });
        return Ok(bill);
    }

    // GET /api/payments/order/5/available-discounts
    [HttpGet("order/{orderId}/available-discounts")]
    [ProducesResponseType<List<AvailableDiscountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailableDiscounts(int orderId, [FromQuery] int? orderItemId = null) =>
        Ok(await _paymentService.GetAvailableDiscountsAsync(orderId, orderItemId));

    // GET /api/payments/order/5/payments
    [HttpGet("order/{orderId}/payments")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<List<PaymentSummaryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetOrderPayments(int orderId) =>
        Ok(await _paymentService.GetOrderPaymentsAsync(orderId));

    // POST /api/payments/order/5/apply-discount
    [HttpPost("order/{orderId}/apply-discount")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<BillPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ApplyDiscount(int orderId, ApplyDiscountDto dto)
    {
        var (bill, error) = await _paymentService.ApplyDiscountAsync(orderId, dto, GetStaffID());
        if (error != null) return BadRequest(error);
        return Ok(bill);
    }

    // POST /api/payments/items/{orderItemId}/apply-item-discount
    [HttpPost("items/{orderItemId}/apply-item-discount")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<BillPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ApplyItemDiscount(int orderItemId, ApplyDiscountDto dto)
    {
        var (bill, error) = await _paymentService.ApplyItemDiscountAsync(orderItemId, dto, GetStaffID());
        if (error != null) return BadRequest(error);
        return Ok(bill);
    }

    // DELETE /api/payments/applied-discount/3
    [HttpDelete("applied-discount/{orderDiscountId}")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RemoveDiscount(int orderDiscountId)
    {
        var (success, error) = await _paymentService.RemoveDiscountAsync(orderDiscountId);
        if (error != null)
        {
            var code = error switch
            {
                var e when e == OrderService.CancelledMessage => "ORDER_CANCELLED",
                var e when e.Contains("fully-paid") => "ORDER_ALREADY_PAID",
                var e when e.Contains("not found") => "NOT_FOUND",
                var e when e.Contains("already paid exceeds") => "DISCOUNT_EXCEEDS_PAID_AMOUNT",
                _ => "DISCOUNT_ERROR"
            };
            return BadRequest(new ErrorDto { Message = error, Code = code });
        }
        return NoContent();
    }

    // DELETE /api/payments/applied-item-discount/3
    [HttpDelete("applied-item-discount/{orderItemDiscountId}")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RemoveItemDiscount(int orderItemDiscountId)
    {
        var (success, error) = await _paymentService.RemoveItemDiscountAsync(orderItemDiscountId);
        if (error != null)
        {
            var code = error switch
            {
                var e when e == OrderService.CancelledMessage => "ORDER_CANCELLED",
                var e when e.Contains("fully-paid") => "ORDER_ALREADY_PAID",
                var e when e.Contains("not found") => "NOT_FOUND",
                var e when e.Contains("already paid exceeds") => "DISCOUNT_EXCEEDS_PAID_AMOUNT",
                _ => "DISCOUNT_ERROR"
            };
            return BadRequest(new ErrorDto { Message = error, Code = code });
        }
        return NoContent();
    }

    // POST /api/payments/order/{ID}/pay
    [HttpPost("order/{orderId}/pay")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<PaymentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Pay(int orderId, ProcessPaymentDto dto)
    {
        var (payment, error, code) = await _paymentService
            .ProcessPaymentAsync(orderId, dto, GetStaffID(), GetRole());

        if (error != null) return PaymentError(error, code);

        var order = await _orderService.GetOrderByIdAsync(orderId);
        await BroadcastPaymentEventAsync(orderId, order, payment!);

        if (payment!.OrderFullyPaid)
            payment.KitchenTicketsCreated = await AutoSendTakeawayAsync(orderId, order);

        return Ok(payment);
    }

    // POST /api/payments/order/{ID}/pay-partial
    [HttpPost("order/{orderId}/pay-partial")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<PaymentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PayPartial(int orderId, ProcessPartialPaymentDto dto)
    {
        var (payment, error, code) = await _paymentService
            .ProcessPartialPaymentAsync(orderId, dto, GetStaffID(), GetRole());

        if (error != null) return PaymentError(error, code);

        var order = await _orderService.GetOrderByIdAsync(orderId);
        await BroadcastPaymentEventAsync(orderId, order, payment!);

        if (payment!.OrderFullyPaid)
            payment.KitchenTicketsCreated = await AutoSendTakeawayAsync(orderId, order);

        return Ok(payment);
    }

    // Takeaway orders are paid before the kitchen sees them. When a payment makes a
    // takeaway order fully paid, send its unsent items to the kitchen through the SAME
    // path as POST /orders/{id}/send-to-kitchen (same tickets, PrintOnly handling and
    // NewTicket broadcasts). The payment is already committed: a failure here is logged
    // and ignored (items stay unsent, the manual Send still works) and never changes the
    // payment response. Double tickets are impossible: SendToKitchenAsync takes the order
    // row lock and only picks items that have no ticket yet.
    private async Task<int> AutoSendTakeawayAsync(int orderId, OrderDto? order)
    {
        try
        {
            if (order == null || order.OrderType != "Takeaway") return 0;

            if (!order.Items.Any(i => !i.IsVoided && !i.SentToKitchen)) return 0;

            var (tickets, error) = await _orderService.SendToKitchenAsync(orderId, GetStaffID());

            if (error != null)
            {
                // Expected when a manual send won the race (no new items).
                _logger.LogWarning(
                    "Takeaway auto-send skipped for order {OrderId}: {Error}", orderId, error);
                return 0;
            }

            await _kitchenHub.SendNewTicketsAsync(_logger, tickets);

            return tickets.Count;
        }
        catch (Exception ex)
        {
            // Order ID and message only (no exception object, no request data).
            _logger.LogError(
                "Takeaway auto-send failed for order {OrderId}: {Message}", orderId, ex.Message);
            return 0;
        }
    }

    private async Task BroadcastPaymentEventAsync(int orderId, OrderDto? order, PaymentDto payment)
    {
        if (payment.OrderFullyPaid)
        {
            await _orderHub.Clients.All.TrySendAsync(_logger, "OrderPaid", new
            {
                orderID = orderId,
                dailyOrderNumber = order?.DailyOrderNumber ?? 0,
                orderBusinessDate = order?.OrderBusinessDate.ToString("yyyy-MM-dd") ?? "",
                paymentID = payment.PaymentID,
                amount = payment.Amount,
                paymentMethod = payment.PaymentMethod
            });
        }
        else
        {
            await _orderHub.Clients.All.TrySendAsync(_logger, "OrderPartiallyPaid", new
            {
                orderID = orderId,
                dailyOrderNumber = order?.DailyOrderNumber ?? 0,
                amountPaid = payment.Amount,
                remainingAmount = payment.RemainingAmount
            });
        }
    }

    // POST /api/payments/refund
    [HttpPost("refund")]
    [Authorize(Roles = RoleNames.AdminOrCashier)]
    [ProducesResponseType<RefundDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ErrorDto>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Refund(CreateRefundDto dto)
    {
        var (refund, error) = await _paymentService.CreateRefundAsync(dto, GetStaffID(), GetRole());
        if (error != null)
        {
            var code = error switch
            {
                var e when IsShiftRequired(e) => "SHIFT_REQUIRED",
                var e when e.Contains("greater than zero") => "INVALID_REFUND_AMOUNT",
                var e when e.Contains("not found") => "NOT_FOUND",
                var e when e.Contains("completed payment") => "INVALID_PAYMENT_STATUS",
                var e when e.Contains("exceeds") => "REFUND_EXCEEDS_AMOUNT",
                _ => "REFUND_ERROR"
            };
            return BadRequest(new ErrorDto { Message = error, Code = code });
        }
        // A refund changes the cash expected in a shift. Signal only, no values.
        await _orderHub.Clients.All.TrySendAsync(_logger, "ShiftChanged", new { shiftID = (int?)null });
        return Ok(refund);
    }
}
