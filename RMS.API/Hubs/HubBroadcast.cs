using Microsoft.AspNetCore.SignalR;
using RMS.Application.DTOs;

namespace RMS.API.Hubs;

public static class HubBroadcast
{
    // Broadcasts happen after the database commit, so a failed send must be logged and
    // swallowed: the request itself already succeeded.
    public static async Task TrySendAsync(
        this IClientProxy clients, ILogger logger, string method, object? arg)
    {
        try
        {
            await clients.SendAsync(method, arg);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SignalR broadcast '{Method}' failed after the change was saved.", method);
        }
    }

    // Sends each newly created kitchen ticket to its station group (Kitchen / Bar).
    // Used by send-to-kitchen and by the takeaway auto-send after payment.
    public static async Task SendNewTicketsAsync(
        this IHubContext<KitchenHub> kitchenHub,
        ILogger logger,
        IEnumerable<KitchenTicketDto> tickets)
    {
        foreach (var ticket in tickets)
        {
            await kitchenHub.Clients
                .Group(ticket.Station)
                .TrySendAsync(logger, "NewTicket", ticket);
        }
    }
}
