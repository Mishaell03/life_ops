using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AuthService.Controllers;

[ApiController]
[AllowAnonymous]
[Route("health/users-service")]
public sealed class HealthController : ControllerBase
{
    // Legacy liveness contract; intentionally not a dependency readiness/failover claim.
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public object Get() => new { status = "ok" };
}
