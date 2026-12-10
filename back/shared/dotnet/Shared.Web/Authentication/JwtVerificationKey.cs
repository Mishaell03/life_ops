using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Shared.Web.Authentication;

#pragma warning disable SYSLIB5006

public sealed class JwtVerificationKey : IDisposable
{
    private readonly MLDsa _key;
    public MlDsaSecurityKey SecurityKey { get; }
    public string KeyId { get; }

    public JwtVerificationKey(IConfiguration configuration)
    {
        if (!MLDsa.IsSupported)
        {
            throw new PlatformNotSupportedException("ML-DSA is not supported on this platform.");
        }

        var value = configuration["AUTH_JWT_PUBLIC_KEY"]
                    ?? throw new InvalidOperationException("AUTH_JWT_PUBLIC_KEY is required.");

        var publicKey = Convert.FromBase64String(value);

        if (publicKey.Length != 1952)
        {
            throw new InvalidOperationException("Invalid ML-DSA-65 public key size.");
        }

        _key = MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa65, publicKey);
        KeyId = Base64UrlEncoder.Encode(SHA256.HashData(publicKey));
        SecurityKey = new MlDsaSecurityKey(_key)
        {
            KeyId = KeyId
        };
    }

    public void Dispose()
    {
        SecurityKey.Dispose();
        _key.Dispose();
    }
}

#pragma warning restore SYSLIB5006