using AuthService.Models.Auth;
using AuthService.Security;
using AuthService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AuthService.Controllers;

[ApiController]
[Authorize]
[Route("session")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SessionController(SessionLifecycleService sessions) : ControllerBase
{
    [HttpPost("device")]
    [RequestSizeLimit(4096)]
    public Task<DeviceInfoResponse> Device(DeviceInfoRequest request, CancellationToken cancellationToken) =>
        sessions.InitializeDeviceAsync(ProviderLinkSession.FromPrincipal(User), request, cancellationToken);

    [HttpPost("bootstrap")]
    [RequestSizeLimit(4096)]
    public Task<SessionBootstrapResponse> Bootstrap(SessionBootstrapRequest request, CancellationToken cancellationToken) =>
        sessions.BootstrapAsync(ProviderLinkSession.FromPrincipal(User), request, cancellationToken);
}
