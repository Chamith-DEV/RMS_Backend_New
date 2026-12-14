using RMS.Application.DTOs;

namespace RMS.Application.Interfaces;

public interface IKitchenService
{
    Task<(List<KitchenTicketDto> tickets, string? error)> GetTicketsByStationAsync(string station);
    Task<(List<KitchenTicketDto> tickets, string? error)> GetActiveTicketsByStationAsync(string station);
    // Null when there is no such ticket.
    Task<DateTime?> GetSentAtAsync(int kotId);
    Task<KitchenTicketDto?> GetTicketAsync(int kotId);

    Task<(KitchenTicketDto? ticket, string? error)> AcceptTicketAsync(int kotId, int staffID);
    Task<(KitchenTicketDto? ticket, string? error)> MarkReadyAsync(int kotId, int staffID);
}