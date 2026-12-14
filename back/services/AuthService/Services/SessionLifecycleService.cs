using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Security;
using Npgsql;
using Shared.Infrastructure.Errors;
using Shared.Infrastructure.Extensions;

namespace AuthService.Services;

public sealed class SessionLifecycleService(SessionRepository sessions, AppVersionRepository versions)
{
    public Task<DeviceInfoResponse> InitializeDeviceAsync(ProviderLinkSession identity, DeviceInfoRequest request, CancellationToken ct) =>
        ExecuteAsync(async token =>
        {
            Validate(request.AppVersion, request.DeviceName);
            if (request.Platform is not ("android" or "ios" or "web" or "windows" or "linux" or "macos"))
                throw new BackendException("VALIDATION_ERROR");
            await SupportedVersionAsync(request.Platform, request.AppVersion, token);
            await sessions.InitializeDeviceAsync(identity, request, token);
            return new DeviceInfoResponse(true);
        }, ct);

    public Task<SessionBootstrapResponse> BootstrapAsync(ProviderLinkSession identity, SessionBootstrapRequest request, CancellationToken ct) =>
        ExecuteAsync(async token =>
        {
            Validate(request.AppVersion, request.DeviceName);
            var current = await sessions.ReadCurrentAsync(identity, token);
            if (string.IsNullOrEmpty(current.Platform) || string.IsNullOrEmpty(current.DeviceName) || string.IsNullOrEmpty(current.AppVersion))
                throw new BackendException("AUTH_REGISTRATION_INCOMPLETE");
            var version = await SupportedVersionAsync(current.Platform, request.AppVersion, token);
            var changed = !string.Equals(current.AppVersion, version.Version, StringComparison.Ordinal);
            // Legacy bootstrap reports changes but does not overwrite stored initialization metadata.
            return new SessionBootstrapResponse(current.NeedsRenewal, changed, changed ? version.ReleaseNotes : null);
        }, ct);

    private async Task<AppVersion> SupportedVersionAsync(string platform, string version, CancellationToken ct)
    {
        var result = await versions.FindAsync(platform, version, ct) ?? throw new BackendException("NOT_FOUND");
        if (result.ForceUpdate) throw new BackendException("FORBIDDEN");
        return result;
    }

    private static void Validate(string version, string device)
    {
        if (version is not { Length: > 0 and <= 32 } || !version.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') ||
            device is not { Length: >= 3 and <= 32 } || !device.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new BackendException("VALIDATION_ERROR");
    }

    private static async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try { return await operation(timeout.Token); }
        catch (Exception e) when (e is NpgsqlException or ShardRoutingException or TimeoutException ||
                                  e is OperationCanceledException && !ct.IsCancellationRequested)
        { throw new BackendException("SERVICE_UNAVAILABLE"); }
    }
}
