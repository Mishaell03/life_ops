using AuthService.Models.Auth;
using AuthService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace AuthService.Controllers;

[ApiController]
[Route("auth")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AuthController(
    AuthenticationService authentication) : ControllerBase
{
    [HttpPost("start")]
    [AllowAnonymous]
    public async Task<VerificationResponse> Start(
        StartVerificationRequest request)
    {
        return await authentication.StartAsync(
            request,
            GetProof(),
            GetTargetUri());
    }

    [HttpPost("verify")]
    [AllowAnonymous]
    public async Task<VerifyResponse> Verify(
        CompleteVerificationRequest request,
        CancellationToken cancellationToken)
    {
        return await authentication.VerifyAsync(
            request,
            GetProof(),
            GetTargetUri(),
            HttpContext.Connection.RemoteIpAddress,
            cancellationToken);
    }

    [HttpPost("telegram")]
    [AllowAnonymous]
    public async Task<VerifyResponse> Telegram(
        TelegramVerificationRequest request,
        CancellationToken cancellationToken)
    {
        return await authentication.TelegramAsync(
            request,
            GetProof(),
            GetTargetUri(),
            HttpContext.Connection.RemoteIpAddress,
            cancellationToken);
    }

    [HttpPost("yandex")]
    [AllowAnonymous]
    public async Task<YandexAuthorizationResponse> Yandex(
        YandexAuthorizationRequest request,
        CancellationToken cancellationToken)
    {
        return await authentication.YandexAsync(request, GetProof(), GetTargetUri(), cancellationToken,
            HttpContext.Connection.RemoteIpAddress);
    }

    [HttpPost("yandex/callback")]
    [AllowAnonymous]
    public async Task<VerifyResponse> YandexCallback(
        YandexCallbackRequest request,
        CancellationToken cancellationToken)
    {
        return await authentication.YandexCallbackAsync(request, GetProof(), GetTargetUri(),
            HttpContext.Connection.RemoteIpAddress, cancellationToken);
    }

    [HttpPost("recovery")]
    [Authorize]
    public async Task<RecoveryKeyResponse> CreateRecoveryKey(
        RecoveryKeyPayload request,
        CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(
            User.FindFirst("sub")!.Value);

        var sessionId = Guid.Parse(
            User.FindFirst("sid")!.Value);

        return await authentication.CreateRecoveryKeyAsync(
            userId,
            sessionId,
            request,
            cancellationToken);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<AuthTokensResponse> Refresh(
        RefreshRequest request,
        CancellationToken cancellationToken)
    {
        return await authentication.RefreshAsync(
            request,
            GetProof(),
            GetTargetUri(),
            cancellationToken);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(
        CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(
            User.FindFirst("sub")!.Value);

        var sessionId = Guid.Parse(
            User.FindFirst("sid")!.Value);

        await authentication.LogoutAsync(
            userId,
            sessionId,
            cancellationToken);

        return NoContent();
    }

    private string? GetProof()
    {
        var headers = Request.Headers["DPoP"];

        return headers.Count == 1
            ? headers[0]
            : null;
    }

    private string GetTargetUri()
    {
        return UriHelper.BuildAbsolute(
            Request.Scheme,
            Request.Host,
            Request.PathBase,
            Request.Path);
    }
}
