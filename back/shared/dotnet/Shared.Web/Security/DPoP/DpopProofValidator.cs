using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Shared.Web.Security.DPoP;

public sealed class DpopProofValidator
{
    private const int MaxProofLength = 4096;
    private const int MaxAgeSeconds = 60;
    private const int ClockSkewSeconds = 5;

    private readonly DpopReplayProtection _replay;

    public DpopProofValidator(DpopReplayProtection replay)
    {
        _replay = replay;
    }

    // Validate a proof during registration, login or refresh
    public Task<byte[]?> ValidateForTokenEndpointAsync(
        string? proof,
        string method,
        string targetUri)
    {
        return ValidateAsync(proof, method, targetUri, null, null);
    }

    // Validate a proof for a protected API request
    public Task<byte[]?> ValidateForResourceAsync(
        string? proof,
        string method,
        string targetUri,
        string accessToken,
        byte[] expectedThumbprint)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessToken);
        ArgumentNullException.ThrowIfNull(expectedThumbprint);

        if (expectedThumbprint.Length != 32)
        {
            throw new ArgumentException("Invalid expected thumbprint.");
        }

        return ValidateAsync(
            proof,
            method,
            targetUri,
            accessToken,
            expectedThumbprint);
    }

    private async Task<byte[]?> ValidateAsync(
        string? proof,
        string method,
        string targetUri,
        string? accessToken,
        byte[]? expectedThumbprint)
    {
        if (string.IsNullOrWhiteSpace(proof) ||
            proof.Length > MaxProofLength)
        {
            return null;
        }

        if (targetUri.Contains('?') ||
            targetUri.Contains('#') ||
            !Uri.TryCreate(targetUri, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http") ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ArgumentException("Invalid expected DPoP target URI.");
        }

        byte[] thumbprint;
        string jti;

        try
        {
            var parts = proof.Split('.');

            if (parts.Length != 3)
            {
                return null;
            }

            using var headerDocument = JsonDocument.Parse(JwkThumbprint.Decode(parts[0]));
            using var payloadDocument = JsonDocument.Parse(JwkThumbprint.Decode(parts[1]));

            var header = headerDocument.RootElement;
            var payload = payloadDocument.RootElement;

            EnsureUniqueProperties(header);
            EnsureUniqueProperties(payload);

            // Restrict supported JOSE headers
            if (header.EnumerateObject().Any(p => p.Name is not ("typ" or "alg" or "jwk")))
            {
                return null;
            }

            if (ReadString(header, "typ") != "dpop+jwt" || ReadString(header, "alg") != "ES256")
            {
                return null;
            }

            var jwk = header.GetProperty("jwk");

            EnsureUniqueProperties(jwk);

            if (ReadString(jwk, "kty") != "EC" || ReadString(jwk, "crv") != "P-256" || jwk.TryGetProperty("d", out _))
            {
                return null;
            }

            var x = JwkThumbprint.Decode(ReadString(jwk, "x"));
            var y = JwkThumbprint.Decode(ReadString(jwk, "y"));

            if (x.Length != 32 || y.Length != 32)
            {
                return null;
            }

            // Validate request binding
            if (ReadString(payload, "htm") != method || ReadString(payload, "htu") != targetUri)
            {
                return null;
            }

            jti = ReadString(payload, "jti");

            if (string.IsNullOrWhiteSpace(jti) || jti.Length > 128)
            {
                return null;
            }

            // Validate proof lifetime
            if (!payload.TryGetProperty("iat", out var iat) ||
                iat.ValueKind != JsonValueKind.Number ||
                !iat.TryGetInt64(out var issuedAt))
            {
                return null;
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (issuedAt < now - MaxAgeSeconds || issuedAt > now + ClockSkewSeconds)
            {
                return null;
            }

            // Validate access token binding
            if (accessToken is not null)
            {
                var expectedAth = SHA256.HashData(Encoding.ASCII.GetBytes(accessToken));
                var actualAth = JwkThumbprint.Decode(ReadString(payload, "ath"));

                if (!CryptographicOperations.FixedTimeEquals(expectedAth, actualAth))
                {
                    return null;
                }
            }

            // Verify the ES256 signature
            var signature = JwkThumbprint.Decode(parts[2]);

            if (signature.Length != 64)
            {
                return null;
            }

            using var key = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint
                {
                    X = x,
                    Y = y
                }
            });

            var signedData = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");

            if (!key.VerifyData(
                    signedData,
                    signature,
                    HashAlgorithmName.SHA256,
                    DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            {
                return null;
            }

            thumbprint = JwkThumbprint.Compute(x, y);

            // Ensure the proof belongs to the expected device
            if (expectedThumbprint is not null &&
                !CryptographicOperations.FixedTimeEquals(expectedThumbprint, thumbprint))
            {
                return null;
            }
        }
        catch (Exception exception) when (exception is JsonException
                                              or FormatException
                                              or CryptographicException
                                              or ArgumentException
                                              or InvalidOperationException
                                              or KeyNotFoundException)
        {
            return null;
        }

        // Register proof usage only after validation
        if (!await _replay.TryUseAsync(thumbprint, jti))
        {
            return null;
        }

        return thumbprint;
    }

    private static string ReadString(
        JsonElement element,
        string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"Invalid DPoP property: {name}.");
        }

        return value.GetString() ?? throw new FormatException($"Missing DPoP property: {name}.");
    }

    private static void EnsureUniqueProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Expected a JSON object.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name))
            {
                throw new FormatException("Duplicate JSON property.");
            }
        }
    }
}