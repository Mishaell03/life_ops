using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace AuthService.Tokens;

#pragma warning disable SYSLIB5006

public sealed class JwtSigningKey : IDisposable
{
    public const string Algorithm = "ML-DSA-65";
    private readonly MLDsa _key;
    public MlDsaSecurityKey SecurityKey { get; }
    public SigningCredentials Credentials { get; }
    public string KeyId { get; }

    public JwtSigningKey(IConfiguration configuration)
    {
        if (!MLDsa.IsSupported)
        {
            throw new PlatformNotSupportedException("ML-DSA is not supported on this platform.");
        }

        var value = configuration["AUTH_JWT_PRIVATE_SEED"]
                    ?? throw new InvalidOperationException("AUTH_JWT_PRIVATE_SEED is required.");

        var seed = Convert.FromBase64String(value);

        try
        {
            if (seed.Length != 32)
            {
                throw new InvalidOperationException("JWT private seed must contain 32 bytes.");
            }

            _key = MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa65, seed);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }

        var publicKey = _key.ExportMLDsaPublicKey();

        KeyId = Base64UrlEncoder.Encode(SHA256.HashData(publicKey));

        SecurityKey = new MlDsaSecurityKey(_key)
        {
            KeyId = KeyId
        };

        Credentials = new SigningCredentials(SecurityKey, Algorithm);
    }

    public byte[] ExportPublicKey()
    {
        return _key.ExportMLDsaPublicKey();
    }

    public void Dispose()
    {
        SecurityKey.Dispose();
        _key.Dispose();
    }
}

#pragma warning restore SYSLIB5006