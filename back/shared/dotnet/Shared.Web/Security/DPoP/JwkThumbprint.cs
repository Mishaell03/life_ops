using System.Security.Cryptography;
using System.Text;

namespace Shared.Web.Security.DPoP;

public static class JwkThumbprint
{
    public static byte[] Compute(byte[] x, byte[] y)
    {
        if (x.Length != 32 || y.Length != 32)
        {
            throw new ArgumentException("Invalid P-256 coordinates.");
        }

        // RFC 7638 canonical JWK representation
        var canonical = $"{{\"crv\":\"P-256\",\"kty\":\"EC\"," + $"\"x\":\"{Encode(x)}\",\"y\":\"{Encode(y)}\"}}";

        return SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
    }

    public static string Encode(byte[] value)
    {
        return Convert.ToBase64String(value)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static byte[] Decode(string value)
    {
        if (string.IsNullOrEmpty(value) ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
        {
            throw new FormatException("Invalid Base64URL value.");
        }

        var base64 = value.Replace('-', '+').Replace('_', '/');

        base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');

        var bytes = Convert.FromBase64String(base64);

        if (Encode(bytes) != value)
        {
            throw new FormatException("Non-canonical Base64URL value.");
        }

        return bytes;
    }
}