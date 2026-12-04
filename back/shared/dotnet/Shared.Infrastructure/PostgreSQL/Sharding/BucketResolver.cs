using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Shared.Infrastructure.PostgreSQL.Sharding;

public static class BucketResolver
{
    public const int BucketCount = 1024;
    public const string HashAlgorithm = "sha256-uuid-n-v1";

    public static short Resolve(Guid entityId)
    {
        var bytes = Encoding.ASCII.GetBytes(entityId.ToString("N"));
        var hash = SHA256.HashData(bytes);

        var value = BinaryPrimitives.ReadUInt32BigEndian(hash);

        return (short)(value % BucketCount);
    }
}