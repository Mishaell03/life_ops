using System.Security.Cryptography;
using System.Text;

namespace AuthService.Security;

public sealed class PhoneSecurity
{
    private const byte Version = 1;

    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 1 + NonceSize + TagSize;

    private readonly byte[] _hmacKey;
    private readonly byte[] _encryptionKey;

    public PhoneSecurity(IConfiguration configuration)
    {
        _hmacKey = ReadKey(configuration, "AUTH_PHONE_HMAC_KEY");
        _encryptionKey = ReadKey(configuration, "AUTH_PHONE_ENCRYPTION_KEY");

        if (CryptographicOperations.FixedTimeEquals(_hmacKey, _encryptionKey))
        {
            throw new InvalidOperationException("Phone security keys must be different.");
        }
    }

    // Generate phone lookup hash
    public byte[] Hash(string phone)
    {
        var normalized = PhoneNormalizer.Normalize(phone);
        return HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes(normalized));
    }

    // Encrypt phone number
    public byte[] Encrypt(Guid userId, string phone)
    {
        var normalized = PhoneNormalizer.Normalize(phone);

        var plaintext = Encoding.UTF8.GetBytes(normalized);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);

        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, GetAssociatedData(userId));

        return
        [
            Version, .. nonce, .. tag, .. ciphertext
        ];
    }

    // Decrypt phone number
    public string Decrypt(Guid userId, byte[] payload)
    {
        if (payload.Length <= HeaderSize || payload[0] != Version)
        {
            throw new CryptographicException("Invalid encrypted phone payload.");
        }

        var nonce = payload.AsSpan(1, NonceSize);
        var tag = payload.AsSpan(1 + NonceSize, TagSize);
        var ciphertext = payload.AsSpan(HeaderSize);
        var plaintext = new byte[ciphertext.Length];

        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, GetAssociatedData(userId));

        return Encoding.UTF8.GetString(plaintext);
    }

    // Compare actual phone numbers
    public bool Matches(
        Guid userId,
        string phone,
        byte[] encryptedPhone)
    {
        var normalized = PhoneNormalizer.Normalize(phone);
        var decrypted = Decrypt(userId, encryptedPhone);

        return string.Equals(normalized, decrypted, StringComparison.Ordinal);
    }

    private static byte[] GetAssociatedData(Guid userId)
    {
        return Encoding.UTF8.GetBytes( $"lifeops:phone:v1:{userId:N}");
    }

    private static byte[] ReadKey(
        IConfiguration configuration,
        string name)
    {
        var value = configuration[name];

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{name} is required.");
        }

        var key = Convert.FromBase64String(value);

        if (key.Length != 32)
        {
            throw new InvalidOperationException($"{name} must contain 32 bytes.");
        }

        return key;
    }
}