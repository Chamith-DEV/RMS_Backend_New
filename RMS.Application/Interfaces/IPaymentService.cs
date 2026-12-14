using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IPaymentService
{
    Task<(BillPreviewDto? bill, string? error)> GetBillPreviewAsync(int orderId);
    // orderItemId: judge for that single item; null: for the whole order.
    Task<List<AvailableDiscountDto>> GetAvailableDiscountsAsync(int orderId, int? orderItemId = null);
    Task<List<PaymentSummaryDto>> GetOrderPaymentsAsync(int orderId);

    Task<(BillPreviewDto? bill, ErrorDto? error)> ApplyDiscountAsync(
        int orderId, ApplyDiscountDto dto, int staffID);

    Task<(BillPreviewDto? bill, ErrorDto? error)> ApplyItemDiscountAsync(
        int orderItemId, ApplyDiscountDto dto, int staffID);

    Task<(bool success, string? error)> RemoveDiscountAsync(int orderDiscountId);

    Task<(bool success, string? error)> RemoveItemDiscountAsync(int orderItemDiscountId);

    // code is set only for the payment-amount errors (see PaymentRules); null for every other error.
    Task<(PaymentDto? payment, string? error, string? code)> ProcessPaymentAsync(
        int orderId, ProcessPaymentDto dto, int staffID, string? role);

    Task<(PaymentDto? payment, string? error, string? code)> ProcessPartialPaymentAsync(
        int orderId, ProcessPartialPaymentDto dto, int staffID, string? role);

    Task<(RefundDto? refund, string? error)> CreateRefundAsync(
        CreateRefundDto dto, int staffID, string? role);
}