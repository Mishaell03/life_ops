using AuthService.Models.Auth;
using AuthenticationService = AuthService.Services.AuthenticationService;
using AuthService.Security;
using Microsoft.AspNetCore.Authentication;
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
        StartVerificationRequest request, CancellationToken cancellationToken)
    {
        return await authentication.StartAsync(
            request,
            GetProof(),
            GetTargetUri(), cancellationToken);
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
    [ProducesResponseType(typeof(VerifyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<VerifyResponse>> Telegram(
        TelegramVerificationRequest request,
        CancellationToken cancellationToken)
    {
        var linkSession = await GetProviderSessionAsync();
        if (request.Intent == "link" && linkSession is null) return Challenge();
        var response = await authentication.TelegramAsync(
            request,
            GetProof(),
            GetTargetUri(),
            HttpContext.Connection.RemoteIpAddress,
            cancellationToken,
            linkSession);
        return response is null ? NoContent() : Ok(response);
    }

    [HttpPost("yandex")]
    [AllowAnonymous]
    public async Task<ActionResult<YandexAuthorizationResponse>> Yandex(
        YandexAuthorizationRequest request,
        CancellationToken cancellationToken)
    {
        var linkSession = await GetProviderSessionAsync();
        if (request.Intent == "link" && linkSession is null) return Challenge();
        return Ok(await authentication.YandexAsync(request, GetProof(), GetTargetUri(), cancellationToken,
            HttpContext.Connection.RemoteIpAddress, linkSession));
    }

    [HttpPost("yandex/callback")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(VerifyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<VerifyResponse>> YandexCallback(
        YandexCallbackRequest request,
        CancellationToken cancellationToken)
    {
        var linkSession = await GetProviderSessionAsync();
        if (request.Intent == "link" && linkSession is null) return Challenge();
        var response = await authentication.YandexCallbackAsync(request, GetProof(), GetTargetUri(),
            HttpContext.Connection.RemoteIpAddress, cancellationToken, linkSession);
        return response is null ? NoContent() : Ok(response);
    }

    [HttpPost("recovery")]
    [Authorize]
    [RequestSizeLimit(4096)]
    public async Task<RecoveryKeyResponse> CreateRecoveryKey(
        RecoveryKeyPayload request,
        CancellationToken cancellationToken)
    {
        var identity = ProviderLinkSession.FromPrincipal(User);
        return await authentication.CreateRecoveryKeyAsync(
            identity.UserId,
            identity.SessionId,
            request,
            cancellationToken, identity.Thumbprint);
    }

    [HttpGet("recovery")]
    [Authorize]
    public Task<RecoveryKeyPayload> GetRecoveryKey(CancellationToken cancellationToken) =>
        authentication.GetRecoveryKeyAsync(ProviderLinkSession.FromPrincipal(User), cancellationToken);

    [HttpPut("recovery")]
    [Authorize]
    [RequestSizeLimit(4096)]
    public Task<RecoveryKeyResponse> UpdateRecoveryKey(RecoveryKeyPayload request, CancellationToken cancellationToken) =>
        authentication.UpdateRecoveryKeyAsync(ProviderLinkSession.FromPrincipal(User), request, cancellationToken);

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

    [HttpGet("profile")]
    [Authorize]
    public Task<ProfileResponse> Profile(CancellationToken cancellationToken) =>
        authentication.GetProfileAsync(ProviderLinkSession.FromPrincipal(User), cancellationToken);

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

    private async Task<ProviderLinkSession?> GetProviderSessionAsync()
    {
        // AuthenticationMiddleware caches this result, including resource DPoP validation/replay registration.
        // AllowAnonymous does not imply a failed link request may fall back to login.
        var result = await HttpContext.AuthenticateAsync();
        return result.Succeeded ? ProviderLinkSession.FromPrincipal(result.Principal!) : null;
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
