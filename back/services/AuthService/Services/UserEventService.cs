using System.Diagnostics;
using Shared.Infrastructure.GeoIp;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Logging.Models;
using Microsoft.AspNetCore.Routing;

namespace AuthService.Services;

public sealed class UserEventService(IEventLogger events, IGeoIpService geoIp, ILogger<UserEventService> logger)
{
    public UserEvent Context(HttpContext http, string name, short status, Guid? user = null, Guid? session = null,
        string? device = null, string? platform = null, string? error = null, short? wsClose = null)
    {
        try { return BuildContext(http, name, status, user, session, device, platform, error, wsClose); }
        catch (Exception)
        {
            logger.LogWarning("User event context unavailable. Event: {Event}", name);
            return new UserEvent { Event = name, HttpStatusCode = status, ErrorCode = error,
                UserId = user, SessionId = session, DeviceId = device, WsCloseCode = wsClose,
                RequestMethod = "UNKNOWN", RequestPath = "/" };
        }
    }

    private UserEvent BuildContext(HttpContext http, string name, short status, Guid? user, Guid? session,
        string? device, string? platform, string? error, short? wsClose)
    {
        var geo = new GeoIpResult();
        try { geo = geoIp.Resolve(http.Connection.RemoteIpAddress); }
        catch (Exception) { logger.LogWarning("User event GeoIP unavailable."); }
        return new UserEvent
        {
            Event = name, HttpStatusCode = status, ErrorCode = error, WsCloseCode = wsClose,
            UserId = user ?? (Guid.TryParse(http.User.FindFirst("sub")?.Value, out var u) ? u : null),
            SessionId = session ?? (Guid.TryParse(http.User.FindFirst("sid")?.Value, out var s) ? s : null),
            DeviceId = device, Platform = platform, TraceId = Activity.Current?.TraceId.ToString(),
            RequestMethod = http.WebSockets.IsWebSocketRequest ? "WEBSOCKET" : http.Request.Method,
            RequestPath = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "/",
            IpAddress = http.Connection.RemoteIpAddress, CountryCode = geo.CountryCode,
            IsProxy = geo.IsProxy == true || geo.IsVpn == true || geo.IsTor == true || geo.IsHosting == true
                ? true : geo.IsProxy ?? geo.IsVpn ?? geo.IsTor ?? geo.IsHosting
        };
    }

    public async Task WriteAsync(UserEvent userEvent)
    {
        // Logging is bounded and best effort after business work. No fire-and-forget task or payload/exception logging.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await events.LogUserEventAsync(userEvent, timeout.Token).WaitAsync(timeout.Token); }
        catch (Exception) { logger.LogWarning("User event persistence unavailable. Event: {Event}", userEvent.Event); }
    }
}
