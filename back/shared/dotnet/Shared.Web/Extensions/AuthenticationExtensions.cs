using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shared.Web.Authentication;
using Shared.Web.Security.DPoP;

namespace Shared.Web.Extensions;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddLifeOpsAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var issuer = configuration["AUTH_JWT_ISSUER"] ?? "lifeops-auth";
        var audience = configuration["AUTH_JWT_AUDIENCE"] ?? "lifeops-api";

        services.AddSingleton<JwtVerificationKey>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddSingleton<DpopReplayProtection>();
        services.AddSingleton<DpopProofValidator>();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwtVerificationKey>((options, key) =>
            {
                options.MapInboundClaims = false;
                options.SaveToken = false;
                options.IncludeErrorDetails = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = key.SecurityKey,

                        ValidateIssuer = true,
                        ValidIssuer = issuer,

                        ValidateAudience = true,
                        ValidAudience = audience,

                        ValidateLifetime = true,
                        RequireExpirationTime = true,
                        RequireSignedTokens = true,

                        ValidAlgorithms = ["ML-DSA-65"],
                        ValidTypes = ["lifeops-access+jwt"],

                        TryAllIssuerSigningKeys = false,

                        NameClaimType = "sub",

                        ClockSkew = TimeSpan.Zero
                    };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        var userId = context.Principal?.FindFirst("sub")?.Value;
                        var sessionId = context.Principal?.FindFirst("sid")?.Value;
                        var language = context.Principal?.FindFirst("lang")?.Value;

                        if (context.SecurityToken is not JsonWebToken jwt ||
                            jwt.Kid != key.KeyId || !Guid.TryParse(userId, out var uid) ||
                            uid == Guid.Empty || !Guid.TryParse(sessionId, out var sid) ||
                            sid == Guid.Empty || language is not ("ru" or "en"))
                        {
                            context.Fail("Invalid access token.");
                        }

                        return Task.CompletedTask;
                    }
                };

                DpopAuthentication.Configure(options);

            }).ValidateOnStart();

        services.AddAuthorization();

        return services;
    }
}