using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using StackExchange.Redis;

namespace Shared.Web.Security.DPoP;

public static class DpopAuthentication
{
    private static readonly object UnavailableKey = new();

    public static void Configure(JwtBearerOptions options)
    {
        options.Challenge = "DPoP";

        // Accept only DPoP authorization
        options.Events.OnMessageReceived = context =>
        {
            var headers = context.Request.Headers.Authorization;

            if (headers.Count == 0)
            {
                context.NoResult();
                return Task.CompletedTask;
            }

            var authorization = headers.Count == 1
                ? headers[0]
                : null;

            const string prefix = "DPoP ";

            if (authorization is null || !authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                context.Fail("DPoP authorization is required.");
                return Task.CompletedTask;
            }

            var token = authorization[prefix.Length..];

            if (token.Length == 0 || token.Length > 16384 || token.Any(char.IsWhiteSpace))
            {
                context.Fail("Invalid access token.");
                return Task.CompletedTask;
            }

            context.Token = token;

            return Task.CompletedTask;
        };

        // Preserve the existing LifeOps claim validation
        var previousValidation = options.Events.OnTokenValidated;

        options.Events.OnTokenValidated = async context =>
        {
            await previousValidation(context);

            if (context.Result is { Succeeded: false })
            {
                return;
            }

            if (context.SecurityToken is not JsonWebToken token)
            {
                context.Fail("Invalid access token.");
                return;
            }

            var thumbprint = ReadThumbprint(token);

            if (thumbprint is null)
            {
                context.Fail("Missing token key binding.");
                return;
            }

            var proofHeaders = context.Request.Headers["DPoP"];

            if (proofHeaders.Count != 1)
            {
                context.Fail("DPoP proof is required.");
                return;
            }

            var request = context.Request;

            var targetUri = UriHelper.BuildAbsolute(
                request.Scheme,
                request.Host,
                request.PathBase,
                request.Path);

            var validator = context.HttpContext.RequestServices
                .GetRequiredService<DpopProofValidator>();

            byte[]? verifiedThumbprint;

            try
            {
                context.HttpContext.RequestAborted.ThrowIfCancellationRequested();
                verifiedThumbprint =
                    await validator.ValidateForResourceAsync(
                        proofHeaders[0],
                        request.Method,
                        targetUri,
                        token.EncodedToken,
                        thumbprint).WaitAsync(TimeSpan.FromSeconds(10), context.HttpContext.RequestAborted);
            }
            catch (Exception e) when (!context.HttpContext.RequestAborted.IsCancellationRequested &&
                                      e is RedisConnectionException or RedisTimeoutException or TimeoutException)
            {
                context.HttpContext.Items[UnavailableKey] = true;

                context.Fail("DPoP replay protection unavailable.");
                return;
            }

            if (verifiedThumbprint is null)
            {
                context.Fail("Invalid DPoP proof.");
            }
        };

        // Return a temporary failure when Redis is unavailable
        var previousChallenge = options.Events.OnChallenge;

        options.Events.OnChallenge = async context =>
        {
            if (context.HttpContext.Items.ContainsKey(UnavailableKey))
            {
                context.HandleResponse();

                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.Response.Headers["Retry-After"] = "3";

                return;
            }

            await previousChallenge(context);
        };
    }

    private static byte[]? ReadThumbprint(JsonWebToken token)
    {
        try
        {
            using var document = JsonDocument.Parse(JwkThumbprint.Decode(token.EncodedPayload));
            var payload = document.RootElement;

            if (!payload.TryGetProperty("cnf", out var cnf) ||
                cnf.ValueKind != JsonValueKind.Object ||
                !cnf.TryGetProperty("jkt", out var jkt) ||
                jkt.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var value = jkt.GetString();

            if (value is null || value.Length != 43)
            {
                return null;
            }

            var thumbprint = JwkThumbprint.Decode(value);

            return thumbprint.Length == 32
                ? thumbprint
                : null;
        }
        catch (Exception exception) when (
            exception is JsonException
                or FormatException
                or InvalidOperationException)
        {
            return null;
        }
    }
}
