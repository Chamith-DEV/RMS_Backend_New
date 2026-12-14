using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using RMS.Application.Interfaces;

namespace RMS.API.Hubs;

// Tracks open hub connections per staff member so a deactivated / re-roled / reset user
// can be disconnected immediately. Entries are removed on disconnect (see TrackedHub).
public class HubConnectionRegistry : IStaffSessionRevoker
{
    private readonly ConcurrentDictionary<int, ConcurrentDictionary<string, HubCallerContext>> _byStaff = new();

    public void Add(int staffId, HubCallerContext context)
    {
        var connections = _byStaff.GetOrAdd(staffId, _ => new());
        connections[context.ConnectionId] = context;
    }

    public void Remove(int staffId, string connectionId)
    {
        if (!_byStaff.TryGetValue(staffId, out var connections)) return;
        connections.TryRemove(connectionId, out _);
        if (connections.IsEmpty)
            _byStaff.TryRemove(new KeyValuePair<int, ConcurrentDictionary<string, HubCallerContext>>(staffId, connections));
    }

    // Aborts only this user's connections. They are removed from the registry by
    // OnDisconnectedAsync once SignalR tears them down.
    public void RevokeConnections(int staffId)
    {
        if (!_byStaff.TryGetValue(staffId, out var connections)) return;
        foreach (var context in connections.Values)
            context.Abort();
    }
}
