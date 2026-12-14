using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IOrderService
{
    Task<OrderDto?> GetOrderByIdAsync(int id);
    Task<OrderDto?> GetActiveOrderForTableAsync(int tableId);

    // Opens the order for a checked-in booking, or returns the one it already has (created = false).
    Task<(OrderDto? order, bool created, ErrorDto? error)> CreateOrderForReservationAsync(
        int reservationId, int staffID);
    Task<(OrderDto? order, ErrorDto? error)> CreateDineInOrderAsync(
        CreateDineInOrderDto dto, int staffID, bool isAdmin = false);

    Task<(OrderDto? order, ErrorDto? error)> CreateTakeawayOrderAsync(
        CreateTakeawayOrderDto dto, int staffID);

    Task<(OrderDto? order, ErrorDto? error)> AddItemsAsync(
        int orderId, List<AddOrderItemDto> items, int staffID);

    // Read-only: what unsaved items would cost, before discounts and tax. error.Code is INVALID_ITEM.
    Task<(PricePreviewDto? preview, ErrorDto? error)> PreviewPriceAsync(List<AddOrderItemDto> items);

    // error.Code is NOT_FOUND, CUSTOMER_NOT_FOUND, ORDER_CANCELLED or ORDER_ALREADY_PAID.
    Task<(OrderDto? order, bool changed, ErrorDto? error)> SetCustomerAsync(int orderId, SetOrderCustomerDto dto);

    Task<(bool success, string? error)> VoidItemAsync(
        int orderId, int orderItemId, VoidOrderItemDto dto, int staffID,
        // Filled with "name: reason" for each discount the void took off.
        List<string>? removedDiscounts = null);

    // The kitchen tickets that hold this order item (one per station). Empty when never sent.
    Task<List<KitchenTicketDto>> GetTicketsForOrderItemAsync(int orderItemId);

    // Returns the updated order and the tickets that were cancelled (for the KDS broadcast).
    // error.Code is NOT_FOUND, REASON_TOO_LONG, ORDER_HAS_PAYMENTS or ORDER_CANCELLED.
    Task<(OrderDto? order, List<KitchenTicketDto> cancelledTickets, ErrorDto? error)> CancelOrderAsync(
        int orderId, CancelOrderDto dto, int staffID);

    Task<(List<KitchenTicketDto> tickets, string? error)> SendToKitchenAsync(
        int orderId, int staffID);

    Task<List<OrderDto>> GetActiveOrdersAsync(string? orderType, int? tableId, DateOnly? date);

    // status is already validated: "Paid", "Cancelled" or "All".
    Task<List<OrderHistoryItemDto>> GetOrderHistoryAsync(DateOnly date, string status, string? search);
}