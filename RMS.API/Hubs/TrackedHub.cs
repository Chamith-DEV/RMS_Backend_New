using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace RMS.API.Hubs;

// Base class for every hub: registers the connection under the signed-in staff member
// and always removes it again on disconnect so the registry cannot leak.
public abstract class TrackedHub : Hub
{
    private readonly HubConnectionRegistry _registry;

    protected TrackedHub(HubConnectionRegistry registry)
    {
        _registry = registry;
    }

    private int? StaffId =>
        int.TryParse(Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    public override async Task OnConnectedAsync()
    {
        if (StaffId is int id) _registry.Add(id, Context);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (StaffId is int id) _registry.Remove(id, Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
