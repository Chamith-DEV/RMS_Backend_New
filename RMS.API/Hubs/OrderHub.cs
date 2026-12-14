using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace RMS.API.Hubs;

// All connected POS terminals, waiter tablets, and cashier
// screens connect here to receive live order mutations.
// No groups needed — every authenticated staff member sees
// every order event, since any terminal may need to know
// about any order (e.g. a cashier covering another table).
[Authorize]
public class OrderHub : TrackedHub
{
    public OrderHub(HubConnectionRegistry registry) : base(registry) { }
}