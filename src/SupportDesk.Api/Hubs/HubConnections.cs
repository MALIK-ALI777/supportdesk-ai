using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace SupportDesk.Api.Hubs;

// Remembers who is connected so a role change can drop that person's live
// connections. Otherwise a demoted agent would stay in the staff group
// until they closed the tab. (Single server only, like the hub itself.)
public class HubConnections
{
    private readonly ConcurrentDictionary<string, (int UserId, HubCallerContext Context)> _open = new();

    public void Add(int userId, HubCallerContext context) =>
        _open[context.ConnectionId] = (userId, context);

    public void Remove(string connectionId) => _open.TryRemove(connectionId, out _);

    public void Disconnect(int userId)
    {
        foreach (var (owner, context) in _open.Values)
        {
            if (owner == userId)
                context.Abort();
        }
    }
}
