using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace RMS.API.Hubs;

[Authorize]
public class StockAlertHub : TrackedHub
{
    public StockAlertHub(HubConnectionRegistry registry) : base(registry) { }

    private static readonly HashSet<string> AllowedRoles = new() { "Admin", "Storekeeper" };

    public override async Task OnConnectedAsync()
    {
        var role = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (role != null && AllowedRoles.Contains(role))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "StockAlerts");
        }
        await base.OnConnectedAsync();
    }
}