using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace RMS.API.Hubs;

// Kitchen and Bar screens connect here and join their station group.
// When a new ticket is created or updated, the server broadcasts only
// to the relevant station group — Kitchen staff don't see Bar tickets
// and vice versa.
[Authorize]
public class KitchenHub : TrackedHub
{
    public KitchenHub(HubConnectionRegistry registry) : base(registry) { }

    // Called by the KDS screen on connect — joins the correct group
    // e.g. await connection.invoke("JoinStation", "Kitchen")
    public async Task JoinStation(string station)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, station);
    }

    public async Task LeaveStation(string station)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, station);
    }
}