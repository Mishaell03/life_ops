using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace AuthService.Tokens;

public static class RefreshTokenService
{
    private const string Version = "v1";
    private const int SecretSize = 32;
    private const int EncodedSecretSize = 43;
    public const int TokenLength = 112;

    // Generate a refresh token
    public static string Create(
        Guid userId,
        Guid sessionId)
    {
        if (userId == Guid.Empty || sessionId == Guid.Empty)
        {
            throw new ArgumentException("Invalid user or session ID.");
        }

        var secret = RandomNumberGenerator.GetBytes(SecretSize);

        try
        {
            var encoded = Base64UrlEncoder.Encode(secret);
            return $"{Version}.{userId:N}.{sessionId:N}.{encoded}";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    // Generate a hash for database storage
    public static byte[] Hash(string token)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    // Compare the token with the stored hash
    public static bool Matches(
        string token,
        byte[] storedHash)
    {
        if (token.Length != TokenLength || storedHash.Length != 32)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Hash(token), storedHash);
    }

    // Extract routing information
    public static bool TryReadRoute(
        string? token,
        out Guid userId,
        out Guid sessionId)
    {
        userId = Guid.Empty;
        sessionId = Guid.Empty;

        if (token is null || token.Length != TokenLength)
        {
            return false;
        }

        var parts = token.Split('.');

        if (parts.Length != 4 || parts[0] != Version ||
            parts[1].Length != 32 || parts[2].Length != 32 ||
            parts[3].Length != EncodedSecretSize)
        {
            return false;
        }

        if (!Guid.TryParseExact(parts[1], "N", out var uid) ||
            !Guid.TryParseExact(parts[2], "N", out var sid) ||
            uid == Guid.Empty || sid == Guid.Empty)
        {
            return false;
        }

        if (!parts[3].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return false;
        }

        userId = uid;
        sessionId = sid;

        return true;
    }
}