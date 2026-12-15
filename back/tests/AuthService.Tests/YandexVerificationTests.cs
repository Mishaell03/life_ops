using System.Net;
using System.Security.Cryptography;
using System.Text;
using AuthService.Models.Auth;
using AuthService.Controllers;
using AuthService.Verification;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;

namespace AuthService.Tests;

public sealed class YandexVerificationTests(AuthInfrastructure infrastructure) : IClassFixture<AuthInfrastructure>
{
    internal const string Redirect = "https://client.example/yandex/callback";
    internal const string MobileRedirect = "lifeops://yandex/callback";
    internal static IConfiguration Configuration(bool enabled = true, string? redirects = Redirect, string? mobileRedirect = MobileRedirect) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AUTH_YANDEX_ENABLED"] = enabled.ToString(),
            ["AUTH_YANDEX_CLIENT_ID"] = enabled ? "test-client" : null,
            ["AUTH_YANDEX_CLIENT_SECRET"] = enabled ? "test-secret" : null,
            ["AUTH_YANDEX_REDIRECT_URL_WEB"] = redirects,
            ["AUTH_YANDEX_REDIRECT_URL_MOBILE"] = mobileRedirect
        }).Build();

    internal static string State(YandexAuthorizationResponse response) =>
        QueryHelpers.ParseQuery(new Uri(response.AuthorizationUrl).Query)["state"].ToString();

    private YandexVerificationService Service(OAuthStub? stub = null, IConfiguration? config = null) =>
        new(infrastructure.Redis?.GetDatabase()!, stub ?? new OAuthStub(), config ?? Configuration());

    internal static async Task Error(string expected, Func<Task> action) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<BackendException>(action)).Code);

    [Fact]
    public void YandexExposesOnlyInitializationAndCompleteAuthenticationCallback()
    {
        var endpoints = typeof(AuthController).GetMethods()
            .SelectMany(method => method.GetCustomAttributes<HttpPostAttribute>()
                .Where(attribute => attribute.Template?.StartsWith("yandex", StringComparison.Ordinal) == true)
                .Select(attribute => (Route: attribute.Template, method.ReturnType)))
            .OrderBy(endpoint => endpoint.Route, StringComparer.Ordinal).ToArray();
        Assert.Equal(2, endpoints.Length);
        Assert.Equal("yandex", endpoints[0].Route);
        Assert.Equal(typeof(Task<ActionResult<YandexAuthorizationResponse>>), endpoints[0].ReturnType);
        Assert.Equal("yandex/callback", endpoints[1].Route);
        Assert.Equal(typeof(Task<ActionResult<VerifyResponse>>), endpoints[1].ReturnType);
    }

    [Fact]
    public async Task DisabledNeedsNoCredentialsAndRejectsRequests()
    {
        var service = Service(config: Configuration(false));
        await Error("SERVICE_UNAVAILABLE", () => service.CreateAsync(new(Guid.NewGuid(), "web", "en"), new byte[32]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://client.example/callback")]
    [InlineData("https://user:password@client.example/callback")]
    [InlineData("https://client.example/callback#fragment")]
    [InlineData("javascript:alert(1)")]
    public void InvalidConfigurationFailsWithoutExposingValues(string? redirects)
    {
        Assert.Throws<InvalidOperationException>(() => Service(config: Configuration(redirects: redirects)));
        Assert.Throws<InvalidOperationException>(() => Service(config: Configuration(mobileRedirect: redirects)));
    }

    [Fact]
    public void EnabledRequiresCredentials() => Assert.Throws<InvalidOperationException>(() =>
        Service(config: new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["AUTH_YANDEX_ENABLED"] = "true" }).Build()));

    [RedisFact]
    public async Task ChallengeUsesRandomStateS256AndBoundedTtlAndExactRedirect()
    {
        var service = Service();
        var device = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(32);
        var response = await service.CreateAsync(new(device, "web", "ru"), key);
        var query = QueryHelpers.ParseQuery(new Uri(response.AuthorizationUrl).Query);
        var state = State(response);
        Assert.Equal("https://oauth.yandex.ru/authorize", response.AuthorizationUrl.Split('?')[0]);
        Assert.Equal(43, state.Length);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal(Redirect, query["redirect_uri"]);
        Assert.Equal(600, response.ExpiresIn);
        var db = infrastructure.Redis.GetDatabase();
        var redisKey = "auth:ya:state:" + state;
        var verifier = (string)(await db.HashGetAsync(redisKey, "code_verifier"))!;
        Assert.Equal(43, verifier.Length);
        Assert.NotEqual(state, verifier);
        Assert.Equal(JwkThumbprint.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), query["code_challenge"]);
        Assert.Equal(device.ToString("D"), await db.HashGetAsync(redisKey, "device_id"));
        Assert.Equal(JwkThumbprint.Encode(key), await db.HashGetAsync(redisKey, "jkt"));
        Assert.InRange((await db.KeyTimeToLiveAsync(redisKey))!.Value.TotalSeconds, 590, 600);
        Assert.NotEqual(state, State(await service.CreateAsync(new(device, "web", "ru"), key)));
    }

    [RedisFact]
    public async Task PlatformSelectsServerRedirectForAuthorizationStateAndTokenExchange()
    {
        foreach (var platform in new[] { "web", "android", "ios", "windows", "linux", "macos" })
        {
            var stub = new OAuthStub();
            var service = Service(stub);
            var device = Guid.NewGuid();
            var key = RandomNumberGenerator.GetBytes(32);
            var response = await service.CreateAsync(new(device, platform, "en"), key);
            var redirect = platform == "web" ? Redirect : MobileRedirect;
            var state = State(response);
            Assert.Equal(redirect, QueryHelpers.ParseQuery(new Uri(response.AuthorizationUrl).Query)["redirect_uri"]);
            Assert.Equal(redirect, await infrastructure.Redis.GetDatabase().HashGetAsync("auth:ya:state:" + state, "redirect_uri"));
            await service.VerifyAsync(new(device, state, "code"), key);
            Assert.Equal(redirect, stub.TokenForm!["redirect_uri"]);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("WEB")]
    [InlineData("unknown")]
    [InlineData(Redirect)]
    public async Task InvalidPlatformIsRejectedBeforeCreatingChallenge(string? platform)
    {
        await Error("BAD_REQUEST", () => Service().CreateAsync(new(Guid.NewGuid(), platform!, "en"), new byte[32]));
    }

    [RedisFact]
    public async Task BindingFailuresDoNotConsumeButSuccessfulCallbackAndReplayDo()
    {
        var stub = new OAuthStub();
        var service = Service(stub);
        var device = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(32);
        var state = State(await service.CreateAsync(new(device, "web", "ru"), key));
        var request = new YandexCallbackRequest(device, state, "test-code");
        await Error("BAD_REQUEST", () => service.VerifyAsync(request with { DeviceId = Guid.NewGuid() }, key));
        await Error("BAD_REQUEST", () => service.VerifyAsync(request, RandomNumberGenerator.GetBytes(32)));
        Assert.Equal(0, stub.Calls);
        var identity = await service.VerifyAsync(request, key);
        Assert.Equal("123456", identity.ProviderUserId);
        Assert.Equal("ru", identity.Language);
        Assert.Equal("login", identity.Intent);
        Assert.Null(identity.Name);
        Assert.Null(identity.Image);
        Assert.Equal(2, stub.Calls);
        await Error("AUTH_CODE_EXPIRED", () => service.VerifyAsync(request, key));
        Assert.Equal(2, stub.Calls);
        Assert.Equal("test-code", stub.TokenForm!["code"]);
        Assert.Equal(Redirect, stub.TokenForm["redirect_uri"]);
        Assert.Equal("test-client", stub.TokenForm["client_id"]);
        Assert.Equal("test-secret", stub.TokenForm["client_secret"]);
        Assert.Equal("authorization_code", stub.TokenForm["grant_type"]);
        Assert.Equal(43, stub.TokenForm["code_verifier"].ToString().Length);
    }

    [RedisFact]
    public async Task ExpiredUnknownAndMalformedStatesNeverCallProvider()
    {
        var stub = new OAuthStub();
        var service = Service(stub);
        var device = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(32);
        var state = State(await service.CreateAsync(new(device, "web", "en"), key));
        await infrastructure.Redis.GetDatabase().KeyExpireAsync("auth:ya:state:" + state, TimeSpan.FromMilliseconds(1));
        await Task.Delay(20);
        await Error("AUTH_CODE_EXPIRED", () => service.VerifyAsync(new(device, state, "code"), key));
        await Error("AUTH_CODE_EXPIRED", () => service.VerifyAsync(new(device, new string('a', 43), "code"), key));
        await Error("BAD_REQUEST", () => service.VerifyAsync(new(device, "invalid", "code"), key));
        Assert.Equal(0, stub.Calls);
    }

    [RedisFact]
    public async Task ConcurrentConsumptionExchangesExactlyOnce()
    {
        var stub = new OAuthStub();
        var service = Service(stub);
        var device = Guid.NewGuid();
        var key = RandomNumberGenerator.GetBytes(32);
        var state = State(await service.CreateAsync(new(device, "web", "en"), key));
        var attempts = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        {
            try { await service.VerifyAsync(new(device, state, "code"), key); return "OK"; }
            catch (BackendException e) { return e.Code; }
        }));
        Assert.Single(attempts, value => value == "OK");
        Assert.Equal(11, attempts.Count(value => value == "AUTH_CODE_EXPIRED"));
        Assert.Equal(2, stub.Calls);
    }

    [RedisFact]
    public async Task ProviderErrorsAreSanitizedAndConsumeState()
    {
        var cases = new (HttpStatusCode TokenStatus, string Token, HttpStatusCode InfoStatus, string Info, string Error)[]
        {
            (HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}", HttpStatusCode.OK, "{}", "AUTH_INVALID_CODE"),
            (HttpStatusCode.BadRequest, "{\"error\":\"bad_verification_code\"}", HttpStatusCode.OK, "{}", "AUTH_INVALID_CODE"),
            (HttpStatusCode.Unauthorized, "{\"error\":\"invalid_client\"}", HttpStatusCode.OK, "{}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.InternalServerError, "private provider details", HttpStatusCode.OK, "{}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, "not-json", HttpStatusCode.OK, "{}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, "[]", HttpStatusCode.OK, "{}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, OAuthStub.Token, HttpStatusCode.ServiceUnavailable, "{}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, OAuthStub.Token, HttpStatusCode.OK, "[]", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, OAuthStub.Token, HttpStatusCode.OK, "{\"id\":\"0\",\"client_id\":\"test-client\"}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, OAuthStub.Token, HttpStatusCode.OK, "{\"id\":123,\"client_id\":\"test-client\"}", "SERVICE_UNAVAILABLE"),
            (HttpStatusCode.OK, OAuthStub.Token, HttpStatusCode.OK, "{\"id\":\"123\",\"client_id\":\"other\"}", "SERVICE_UNAVAILABLE")
        };
        foreach (var item in cases)
        {
            var stub = new OAuthStub { TokenStatus = item.TokenStatus, TokenBody = item.Token, InfoStatus = item.InfoStatus, InfoBody = item.Info };
            var service = Service(stub);
            var device = Guid.NewGuid();
            var key = RandomNumberGenerator.GetBytes(32);
            var state = State(await service.CreateAsync(new(device, "web", "en"), key));
            await Error(item.Error, () => service.VerifyAsync(new(device, state, "code"), key));
            await Error("AUTH_CODE_EXPIRED", () => service.VerifyAsync(new(device, state, "code"), key));
        }
    }

    [RedisFact]
    public async Task NetworkTimeoutAndOversizedResponsesFailClosed()
    {
        foreach (var stub in new[]
        {
            new OAuthStub { Failure = new HttpRequestException("private transport details") },
            new OAuthStub { Failure = new TaskCanceledException("private timeout details") },
            new OAuthStub { TokenBody = new string('a', 65537) }
        })
        {
            var service = Service(stub);
            var device = Guid.NewGuid();
            var key = RandomNumberGenerator.GetBytes(32);
            var state = State(await service.CreateAsync(new(device, "web", "en"), key));
            await Error("SERVICE_UNAVAILABLE", () => service.VerifyAsync(new(device, state, "code"), key));
            await Error("AUTH_CODE_EXPIRED", () => service.VerifyAsync(new(device, state, "code"), key));
        }
    }

    [RedisFact]
    public async Task DistributedCreationLimitsUseIpAndValidatedThumbprintNotDeviceId()
    {
        var a = Service();
        var b = Service();
        var ip = new IPAddress(Guid.NewGuid().ToByteArray());
        for (var i = 0; i < 60; i++)
            await (i % 2 == 0 ? a : b).CreateAsync(new(Guid.NewGuid(), "web", "en"), RandomNumberGenerator.GetBytes(32), ip);
        await Error("TOO_MANY_REQUESTS", () => b.CreateAsync(new(Guid.NewGuid(), "web", "en"), RandomNumberGenerator.GetBytes(32), ip));
        var thumbprint = RandomNumberGenerator.GetBytes(32);
        for (var i = 0; i < 10; i++)
            await (i % 2 == 0 ? a : b).CreateAsync(new(Guid.NewGuid(), "web", "en"), thumbprint, new IPAddress(Guid.NewGuid().ToByteArray()));
        await Error("TOO_MANY_REQUESTS", () => a.CreateAsync(new(Guid.NewGuid(), "web", "en"), thumbprint, new IPAddress(Guid.NewGuid().ToByteArray())));
        var ttl = await infrastructure.Redis.GetDatabase().KeyTimeToLiveAsync("auth:ya:rate:jkt:" + JwkThumbprint.Encode(thumbprint));
        Assert.InRange(ttl!.Value.TotalSeconds, 590, 600);
    }
}

internal sealed class OAuthStub : HttpMessageHandler, IHttpClientFactory
{
    internal const string Token = "{\"access_token\":\"test-token\",\"token_type\":\"bearer\"}";
    public string TokenBody { get; init; } = Token;
    public string InfoBody { get; set; } = "{\"id\":\"123456\",\"client_id\":\"test-client\"}";
    public HttpStatusCode TokenStatus { get; init; } = HttpStatusCode.OK;
    public HttpStatusCode InfoStatus { get; init; } = HttpStatusCode.OK;
    public Exception? Failure { get; init; }
    public Func<Task>? BeforeInfo { get; set; }
    public int Calls;
    public Dictionary<string, Microsoft.Extensions.Primitives.StringValues>? TokenForm;
    public HttpClient CreateClient(string name)
    {
        Assert.Equal(YandexVerificationService.HttpClientName, name);
        return new HttpClient(this, disposeHandler: false) { MaxResponseContentBufferSize = 65536 };
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Calls);
        if (Failure is not null) throw Failure;
        if (request.RequestUri!.AbsoluteUri == "https://oauth.yandex.ru/token")
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            TokenForm = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new(TokenStatus) { Content = new StringContent(TokenBody) };
        }
        Assert.Equal("https://login.yandex.ru/info?format=json", request.RequestUri.AbsoluteUri);
        Assert.Equal("OAuth test-token", request.Headers.Authorization!.ToString());
        if (BeforeInfo is not null) await BeforeInfo();
        return new(InfoStatus) { Content = new StringContent(InfoBody) };
    }
}
