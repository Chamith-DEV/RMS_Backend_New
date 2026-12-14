using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IReceiptService
{
    Task<(ReceiptDto? receipt, string? error)> GetReceiptAsync(int paymentId);
}