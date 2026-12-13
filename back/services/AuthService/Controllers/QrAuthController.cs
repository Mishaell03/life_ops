using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;

namespace AuthService.Controllers;

[ApiController]
[Route("auth/qr")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class QrAuthController(QrAuthenticationService authentication) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public Task Connect() => authentication.ConnectAsync(HttpContext);

    [HttpPost("approve")]
    [Authorize]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> Approve(QrApprovalRequest request, CancellationToken cancellationToken)
    {
        // JWT and resource DPoP proof have already been validated by the existing authentication handler.
        QrApprover approver;
        try
        {
            using var cnf = JsonDocument.Parse(User.FindFirst("cnf")!.Value);
            approver = new(Guid.Parse(User.FindFirst("sub")!.Value), Guid.Parse(User.FindFirst("sid")!.Value),
                JwkThumbprint.Decode(cnf.RootElement.GetProperty("jkt").GetString()!));
        }
        catch (Exception e) when (e is NullReferenceException or FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new BackendException("UNAUTHORIZED");
        }
        await authentication.ApproveAsync(approver, request, cancellationToken);
        return NoContent();
    }
}
