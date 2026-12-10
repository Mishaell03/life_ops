using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AuthService.Tokens;

public sealed class AccessTokenService
{
    public const string TokenType = "lifeops-access+jwt";
    private readonly JwtSigningKey _signingKey;
    private readonly JsonWebTokenHandler _handler = new();
    private readonly object _signingLock = new();
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _ttl;

    public AccessTokenService(
        JwtSigningKey signingKey,
        IConfiguration configuration)
    {
        _signingKey = signingKey;
        _issuer = configuration["AUTH_JWT_ISSUER"] ?? "lifeops-auth";
        _audience = configuration["AUTH_JWT_AUDIENCE"] ?? "lifeops-api";
        _ttl = configuration.GetValue("AUTH_JWT_ACCESS_TTL_SECONDS", 900);
        if (_ttl <= 0 || _ttl > 3600)
        {
            throw new InvalidOperationException("Invalid access token TTL.");
        }
    }

    public string Create(
        Guid userId,
        Guid sessionId,
        string language)
    {
        if (userId == Guid.Empty ||
            sessionId == Guid.Empty)
        {
            throw new ArgumentException("Invalid user or session ID.");
        }

        if (language is not ("ru" or "en"))
        {
            throw new ArgumentException("Unsupported language.");
        }

        var now = DateTime.UtcNow;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _issuer,
            Audience = _audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddSeconds(_ttl),
            TokenType = TokenType,
            SigningCredentials = _signingKey.Credentials,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = userId.ToString("D"),
                ["sid"] = sessionId.ToString("D"),
                ["jti"] = Guid.NewGuid().ToString("N"),
                ["lang"] = language
            }
        };

        lock (_signingLock)
        {
            return _handler.CreateToken(descriptor);
        }
    }
}