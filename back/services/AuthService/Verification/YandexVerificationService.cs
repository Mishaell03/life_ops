using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Security;
using Microsoft.AspNetCore.WebUtilities;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;

namespace AuthService.Verification;

public sealed class YandexVerificationService
{
    public const string HttpClientName = "YandexOAuth";
    public const int ChallengeTtlSeconds = 600;
    private const string KeyPrefix = "auth:ya:state:";
    private readonly IDatabase _redis;
    private readonly IHttpClientFactory _http;
    private readonly bool _enabled;
    private readonly string _clientId;
    private readonly string _clientSecret;
    private readonly HashSet<string> _redirectUris;
    private readonly string _webRedirectUri;
    private readonly string _mobileRedirectUri;

    public YandexVerificationService(IDatabase redis, IHttpClientFactory http, IConfiguration configuration)
    {
        _redis = redis;
        _http = http;
        _enabled = configuration.GetValue("AUTH_YANDEX_ENABLED", false);
        _clientId = configuration["AUTH_YANDEX_CLIENT_ID"] ?? "";
        _clientSecret = configuration["AUTH_YANDEX_CLIENT_SECRET"] ?? "";
        _redirectUris = new HashSet<string>(StringComparer.Ordinal);
        _webRedirectUri = configuration["AUTH_YANDEX_REDIRECT_URL_WEB"] ?? "";
        _mobileRedirectUri = configuration["AUTH_YANDEX_REDIRECT_URL_MOBILE"] ?? "";

        if (!_enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_clientId) || string.IsNullOrWhiteSpace(_clientSecret))
        {
            throw new InvalidOperationException("Yandex client ID and secret are required when Yandex authentication is enabled.");
        }

        foreach (var value in new[] { _webRedirectUri, _mobileRedirectUri })
        {
            // HTTPS web callbacks and explicitly configured app schemes are supported.
            if (value.Length > 2048 || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Fragment) || uri.Scheme is "file" or "data" or "javascript" ||
                (uri.Scheme == "http" && !uri.IsLoopback))
            {
                throw new InvalidOperationException("Valid AUTH_YANDEX_REDIRECT_URL_WEB and AUTH_YANDEX_REDIRECT_URL_MOBILE are required when Yandex authentication is enabled.");
            }
            _redirectUris.Add(value);
        }

    }

    public void EnsureAvailable()
    {
        if (!_enabled)
        {
            throw new BackendException("SERVICE_UNAVAILABLE");
        }
    }

    // The device and thumbprint must already have been validated by AuthenticationService.
    public async Task<YandexAuthorizationResponse> CreateAsync(
        YandexAuthorizationRequest request,
        byte[] verifiedThumbprint,
        IPAddress? clientIp = null,
        ProviderLinkSession? linkSession = null)
    {
        EnsureAvailable();
        if (request.Intent is not ("login" or "link") ||
            (request.Intent == "link") != (linkSession is not null) ||
            linkSession is not null && !CryptographicOperations.FixedTimeEquals(linkSession.Thumbprint, verifiedThumbprint) ||
            request.DeviceId == Guid.Empty || request.Language is not ("ru" or "en") ||
            verifiedThumbprint.Length != 32 ||
            request.Platform is not ("android" or "ios" or "web" or "windows" or "linux" or "macos"))
        {
            throw new BackendException("BAD_REQUEST");
        }

        var redirectUri = request.Platform == "web" ? _webRedirectUri : _mobileRedirectUri;
        var state = JwkThumbprint.Encode(RandomNumberGenerator.GetBytes(32));
        var verifier = JwkThumbprint.Encode(RandomNumberGenerator.GetBytes(32));
        var challenge = JwkThumbprint.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        const string script = """
            if redis.call('EXISTS', KEYS[1]) == 1 then return 0 end
            if tonumber(redis.call('GET', KEYS[2]) or '0') >= 60 or
               tonumber(redis.call('GET', KEYS[3]) or '0') >= 10 then return -1 end
            for i = 2, 3 do
                if redis.call('INCR', KEYS[i]) == 1 then redis.call('EXPIRE', KEYS[i], 600) end
            end
            redis.call('HSET', KEYS[1],
                'device_id', ARGV[1], 'jkt', ARGV[2], 'redirect_uri', ARGV[3],
                'language', ARGV[4], 'code_verifier', ARGV[5], 'intent', ARGV[7],
                'user_id', ARGV[8], 'session_id', ARGV[9])
            redis.call('EXPIRE', KEYS[1], ARGV[6])
            return 1
            """;

        var result = await _redis.ScriptEvaluateAsync(script,
            keys: [KeyPrefix + state, "auth:ya:rate:ip:" + ClientNetworkKey.Hash(clientIp),
                "auth:ya:rate:jkt:" + JwkThumbprint.Encode(verifiedThumbprint)],
            values: [request.DeviceId.ToString("D"), JwkThumbprint.Encode(verifiedThumbprint),
                redirectUri, request.Language, verifier, ChallengeTtlSeconds, request.Intent,
                linkSession?.UserId.ToString("D") ?? "", linkSession?.SessionId.ToString("D") ?? ""]);
        if ((long)result == -1) throw new BackendException("TOO_MANY_REQUESTS");
        if ((long)result != 1)
        {
            throw new BackendException("SERVICE_UNAVAILABLE");
        }

        var url = QueryHelpers.AddQueryString("https://oauth.yandex.ru/authorize", new Dictionary<string, string?>
        {
            ["response_type"] = "code",
            ["client_id"] = _clientId,
            ["redirect_uri"] = redirectUri,
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256"
        });
        return new YandexAuthorizationResponse(url, ChallengeTtlSeconds);
    }

    // Consume once before any external request; failures require a new authorization.
    public async Task<(string ProviderUserId, string Language, string Intent, string? Name, string? Image)> VerifyAsync(
        YandexCallbackRequest request,
        byte[] verifiedThumbprint,
        CancellationToken cancellationToken = default,
        ProviderLinkSession? linkSession = null)
    {
        EnsureAvailable();
        if (request.Intent is not (null or "login" or "link") || request.DeviceId == Guid.Empty || verifiedThumbprint.Length != 32 ||
            request.State is not { Length: 43 } ||
            !request.State.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 2048)
        {
            throw new BackendException("BAD_REQUEST");
        }

        cancellationToken.ThrowIfCancellationRequested();
        const string script = """
            local data = redis.call('HMGET', KEYS[1], 'device_id', 'jkt', 'code_verifier', 'redirect_uri', 'language')
            if not data[1] then return {-1} end
            if data[1] ~= ARGV[1] or data[2] ~= ARGV[2] then return {-2} end
            local intent = redis.call('HGET', KEYS[1], 'intent') or 'login'
            if ARGV[3] ~= '' and ARGV[3] ~= intent then return {-2} end
            if intent == 'link' then
                if ARGV[4] == '' then return {-3} end
                if redis.call('HGET', KEYS[1], 'user_id') ~= ARGV[4] or
                   redis.call('HGET', KEYS[1], 'session_id') ~= ARGV[5] then return {-2} end
            elseif intent ~= 'login' or ARGV[4] ~= '' then return {-2} end
            redis.call('DEL', KEYS[1])
            return {1, data[3], data[4], data[5], intent}
            """;

        var raw = await _redis.ScriptEvaluateAsync(script,
            keys: [KeyPrefix + request.State],
            values: [request.DeviceId.ToString("D"), JwkThumbprint.Encode(verifiedThumbprint), request.Intent ?? "",
                linkSession?.UserId.ToString("D") ?? "", linkSession?.SessionId.ToString("D") ?? ""]).WaitAsync(cancellationToken);
        var result = (RedisResult[])raw!;
        if ((long)result[0] == -1)
        {
            throw new BackendException("AUTH_CODE_EXPIRED");
        }
        if ((long)result[0] == -3) throw new BackendException("UNAUTHORIZED");
        if ((long)result[0] != 1)
        {
            throw new BackendException("BAD_REQUEST");
        }

        var verifier = (string?)result[1];
        var redirectUri = (string?)result[2];
        var language = (string?)result[3];
        var intent = (string?)result[4];
        if (verifier is not { Length: 43 } || redirectUri is null || !_redirectUris.Contains(redirectUri) ||
            language is not ("ru" or "en") || intent is not ("login" or "link"))
        {
            throw new BackendException("SERVICE_UNAVAILABLE");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var profile = await GetIdentityAsync(request.Code, verifier, redirectUri, cancellationToken);
        return (profile.Id, language, intent, profile.Name, profile.Image);
    }

    private async Task<(string Id, string? Name, string? Image)> GetIdentityAsync(string code, string verifier, string redirectUri, CancellationToken ct)
    {
        try
        {
            using var client = _http.CreateClient(HttpClientName);
            using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, "https://oauth.yandex.ru/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = _clientId,
                    ["client_secret"] = _clientSecret,
                    ["code"] = code,
                    ["code_verifier"] = verifier,
                    ["redirect_uri"] = redirectUri
                })
            };
            using var tokenResponse = await client.SendAsync(tokenRequest, ct);
            if (tokenResponse.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                using var error = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(ct));
                if (error.RootElement.ValueKind == JsonValueKind.Object &&
                    error.RootElement.TryGetProperty("error", out var value) && value.ValueKind == JsonValueKind.String &&
                    value.GetString() is "invalid_grant" or "bad_verification_code")
                {
                    throw new BackendException("AUTH_INVALID_CODE");
                }
            }
            if (!tokenResponse.IsSuccessStatusCode)
            {
                throw new BackendException("SERVICE_UNAVAILABLE");
            }

            using var token = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(ct));
            if (token.RootElement.ValueKind != JsonValueKind.Object ||
                !token.RootElement.TryGetProperty("access_token", out var access) || access.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(access.GetString()) ||
                !token.RootElement.TryGetProperty("token_type", out var type) || type.ValueKind != JsonValueKind.String ||
                !string.Equals(type.GetString(), "bearer", StringComparison.OrdinalIgnoreCase))
            {
                throw new BackendException("SERVICE_UNAVAILABLE");
            }

            using var infoRequest = new HttpRequestMessage(HttpMethod.Get, "https://login.yandex.ru/info?format=json");
            infoRequest.Headers.Authorization = new AuthenticationHeaderValue("OAuth", access.GetString());
            using var infoResponse = await client.SendAsync(infoRequest, ct);
            if (!infoResponse.IsSuccessStatusCode)
            {
                throw new BackendException("SERVICE_UNAVAILABLE");
            }
            using var profile = JsonDocument.Parse(await infoResponse.Content.ReadAsStringAsync(ct));
            if (profile.RootElement.ValueKind != JsonValueKind.Object ||
                !profile.RootElement.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                id.GetString() is not { Length: > 0 and <= 255 } userId || !userId.All(char.IsAsciiDigit) ||
                userId.All(c => c == '0') ||
                !profile.RootElement.TryGetProperty("client_id", out var owner) || owner.ValueKind != JsonValueKind.String ||
                owner.GetString() != _clientId)
            {
                throw new BackendException("SERVICE_UNAVAILABLE");
            }
            // Legacy registration metadata comes only from this verified backend response, never request fields.
            string? name = null;
            foreach (var field in new[] { "display_name", "real_name", "first_name" })
            {
                if (profile.RootElement.TryGetProperty(field, out var item) && item.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(item.GetString()))
                {
                    name = string.Concat(item.GetString()!.EnumerateRunes().Where(r => !Rune.IsControl(r)).Take(64).Select(r => r.ToString()));
                    break;
                }
            }
            string? image = null;
            if (profile.RootElement.TryGetProperty("default_avatar_id", out var avatar) && avatar.ValueKind == JsonValueKind.String &&
                avatar.GetString() is { Length: > 0 and <= 128 } avatarId &&
                avatarId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '/'))
                image = "https://avatars.yandex.net/get-yapic/" + avatarId + "/islands-200";
            return (userId, name, image);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or FormatException ||
                                          exception is OperationCanceledException && !ct.IsCancellationRequested)
        {
            // Provider response bodies, tokens, codes and exception details must not be logged.
            throw new BackendException("SERVICE_UNAVAILABLE");
        }
    }
}
