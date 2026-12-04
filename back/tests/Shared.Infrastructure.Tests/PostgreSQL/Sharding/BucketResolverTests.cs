using Shared.Infrastructure.PostgreSQL.Sharding;

namespace Shared.Infrastructure.Tests.PostgreSQL.Sharding;

public sealed class BucketResolverTests
{
    [Theory]
    [InlineData("550e8400-e29b-41d4-a716-446655440000", 432)]
    [InlineData("019b0000-0000-7000-8000-000000000001", 902)]
    [InlineData("019b0000-0000-7000-8000-000000000002", 599)]
    [InlineData("019b0000-0000-7000-8000-000000000003", 339)]
    public void Resolve_ReturnsExpectedBucket(
        string entityId,
        int expected)
    {
        var result = BucketResolver.Resolve(Guid.Parse(entityId));

        Assert.Equal(expected, (int)result);
    }

    [Fact]
    public void Resolve_ReturnsValidBucket()
    {
        for (var i = 0; i < 10_000; i++)
        {
            var result = BucketResolver.Resolve(Guid.NewGuid());

            Assert.InRange(
                (int)result,
                0,
                BucketResolver.BucketCount - 1);
        }
    }

    [Fact]
    public void Resolve_IsDeterministic()
    {
        var entityId = Guid.NewGuid();
        var expected = BucketResolver.Resolve(entityId);

        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(
                expected,
                BucketResolver.Resolve(entityId));
        }
    }
}