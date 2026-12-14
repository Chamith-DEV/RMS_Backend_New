using System.Security.Claims;
using RMS.Application.Interfaces;

namespace RMS.API;

// Reads the actor from the signed-in user's token claims and the client address from the connection.
// UseForwardedHeaders (when enabled) has already replaced RemoteIpAddress with the real client address.
public class HttpAuditContext : IAuditContext
{
    private readonly IHttpContextAccessor _accessor;

    public HttpAuditContext(IHttpContextAccessor accessor) => _accessor = accessor;

    public AuditActor? Actor
    {
        get
        {
            var user = _accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true) return null;
            if (!int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id)) return null;
            return new AuditActor(id, user.FindFirst(ClaimTypes.Name)?.Value, user.FindFirst(ClaimTypes.Role)?.Value);
        }
    }

    public string? ClientIp => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
