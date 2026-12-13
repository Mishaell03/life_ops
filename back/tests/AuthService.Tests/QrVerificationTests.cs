using System.Net;
using System.Security.Cryptography;
using AuthService.Models.Auth;
using AuthService.Verification;
using Shared.Infrastructure.Errors;
using StackExchange.Redis;
using static AuthService.Tests.QrAuthenticationTests;
using static AuthService.Tests.YandexVerificationTests;

namespace AuthService.Tests;

public sealed class QrVerificationTests(AuthInfrastructure infra) : IClassFixture<AuthInfrastructure>
{
    private static QrApprover Approver() => new(Guid.NewGuid(), Guid.NewGuid(), RandomNumberGenerator.GetBytes(32));

    private async Task<(string Lease, IPAddress Ip, QrPayload Payload)> CreateAsync(byte[]? key = null)
    {
        var service = new QrVerificationService(infra.Redis);
        var lease = QrVerificationService.NewId();
        var ip = new IPAddress(Guid.NewGuid().ToByteArray());
        await service.AcquireConnectionAsync(lease, ip);
        var payload = await service.CreateAsync(lease, new(Guid.NewGuid(), "en", PublicKey(), ""), key ?? RandomNumberGenerator.GetBytes(32));
        return (lease, ip, payload);
    }

    [RedisFact]
    public async Task AtomicLifecycleChecksBindingsAndConsumesExactlyOnce()
    {
        var service = new QrVerificationService(infra.Redis);
        var (lease, ip, payload) = await CreateAsync();
        try
        {
            var before = await infra.Redis.GetDatabase().KeyTimeToLiveAsync("auth:qr:challenge:" + payload.ChallengeId);
            Assert.Null(await service.ConsumeAsync(lease, payload));
            await Error("BAD_REQUEST", () => service.ConsumeAsync("wrong-owner", payload));
            await Error("BAD_REQUEST", () => service.ConsumeAsync(lease, payload with { DeviceId = Guid.NewGuid() }));
            await Error("BAD_REQUEST", () => service.ConsumeAsync(lease, payload with { Jkt = QrVerificationService.NewId() }));
            await Error("BAD_REQUEST", () => service.ConsumeAsync(lease, payload with { RecipientPublicKey = PublicKey() }));
            var request = new QrApprovalRequest(payload.ChallengeId, payload.RecipientPublicKey, Envelope());
            await service.ApproveAsync(Approver(), request);
            await Error("CONFLICT", () => service.ApproveAsync(Approver(), request));
            var after = await infra.Redis.GetDatabase().KeyTimeToLiveAsync("auth:qr:challenge:" + payload.ChallengeId);
            Assert.True(after <= before);
            var outcomes = await Task.WhenAll(Enumerable.Range(0, 16).Select(async _ =>
            {
                try { return await service.ConsumeAsync(lease, payload) is not null ? "OK" : "pending"; }
                catch (BackendException e) { return e.Code; }
            }));
            Assert.Single(outcomes, s => s == "OK");
            Assert.Equal(15, outcomes.Count(s => s == "CONFLICT"));
        }
        finally { await service.ReleaseAsync(lease, ip, payload); }
    }

    [RedisFact]
    public async Task ApprovalBeforeSubscriptionIsRecoveredFromPersistedStateAcrossConnections()
    {
        var service = new QrVerificationService(infra.Redis);
        var (lease, ip, payload) = await CreateAsync();
        try
        {
            var approver = Approver();
            var envelope = Envelope();
            await service.ApproveAsync(approver, new(payload.ChallengeId, payload.RecipientPublicKey, envelope));
            await using var otherRedis = await infra.ConnectRedisAsync();
            var queue = await otherRedis.GetSubscriber().SubscribeAsync(QrVerificationService.Channel(payload.ChallengeId));
            try
            {
                var approved = await new QrVerificationService(otherRedis).ConsumeAsync(lease, payload);
                Assert.NotNull(approved);
                Assert.Equal(approver.UserId, approved.Approver.UserId);
                Assert.Equal(envelope, approved.DeviceTransfer);
            }
            finally { await queue.UnsubscribeAsync(); }
        }
        finally { await service.ReleaseAsync(lease, ip, payload); }
    }

    [RedisFact]
    public async Task ExpiryAndCancellationDoNotPermitApprovalOrConsumption()
    {
        var service = new QrVerificationService(infra.Redis);
        var (lease, ip, payload) = await CreateAsync();
        await infra.Redis.GetDatabase().KeyExpireAsync("auth:qr:challenge:" + payload.ChallengeId, TimeSpan.FromMilliseconds(1));
        await Task.Delay(20);
        await Error("AUTH_CODE_EXPIRED", () => service.ApproveAsync(Approver(), new(payload.ChallengeId, payload.RecipientPublicKey, Envelope())));
        await Error("AUTH_CODE_EXPIRED", () => service.ConsumeAsync(lease, payload));
        await service.ReleaseAsync(lease, ip, payload);
        Assert.Null(await infra.Redis.GetDatabase().SortedSetScoreAsync(QrVerificationService.IpKey(ip), lease));

        (lease, ip, payload) = await CreateAsync();
        await service.ReleaseAsync(lease, ip, payload);
        await Error("AUTH_CODE_EXPIRED", () => service.ConsumeAsync(lease, payload));
    }

    [RedisFact]
    public async Task DistributedIpConnectionAndHandshakeLimitsAreBounded()
    {
        await using var otherRedis = await infra.ConnectRedisAsync();
        var a = new QrVerificationService(infra.Redis);
        var b = new QrVerificationService(otherRedis);
        var ip = new IPAddress(Guid.NewGuid().ToByteArray());
        var leases = Enumerable.Range(0, 11).Select(_ => QrVerificationService.NewId()).ToArray();
        var results = await Task.WhenAll(leases.Select(async (lease, n) =>
        {
            try { await (n % 2 == 0 ? a : b).AcquireConnectionAsync(lease, ip); return "OK"; }
            catch (BackendException e) { return e.Code; }
        }));
        Assert.Equal(10, results.Count(s => s == "OK"));
        Assert.Single(results, s => s == "TOO_MANY_REQUESTS");
        foreach (var lease in leases) await a.ReleaseAsync(lease, ip, null);
        Assert.Equal(0, await infra.Redis.GetDatabase().SortedSetLengthAsync(QrVerificationService.IpKey(ip)));
        // Closed connections do not refund the independent per-IP handshake rate budget.
        for (var n = 0; n < 20; n++)
        {
            var lease = QrVerificationService.NewId();
            await a.AcquireConnectionAsync(lease, ip);
            await a.ReleaseAsync(lease, ip, null);
        }
        await Error("TOO_MANY_REQUESTS", () => b.AcquireConnectionAsync(QrVerificationService.NewId(), ip));
    }

    [RedisFact]
    public async Task GlobalConnectionCapacityIsEnforcedAcrossInstances()
    {
        var db = infra.Redis.GetDatabase();
        var entries = Enumerable.Range(0, 2000).Select(_ => new SortedSetEntry(QrVerificationService.NewId(),
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 135000)).ToArray();
        await db.SortedSetAddAsync("auth:qr:connections:all", entries);
        await db.KeyExpireAsync("auth:qr:connections:all", TimeSpan.FromSeconds(136));
        try
        {
            await using var otherRedis = await infra.ConnectRedisAsync();
            await Error("TOO_MANY_REQUESTS", () => new QrVerificationService(otherRedis).AcquireConnectionAsync(
                QrVerificationService.NewId(), new IPAddress(Guid.NewGuid().ToByteArray())));
        }
        finally { await db.SortedSetRemoveAsync("auth:qr:connections:all", entries.Select(e => e.Element).ToArray()); }
    }

    [RedisFact]
    public async Task DpopConnectionAndCreationLimitsCannotBeBypassedByChangingDeviceOrIp()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var service = new QrVerificationService(infra.Redis);
        var first = await CreateAsync(key);
        var second = await CreateAsync(key);
        var thirdLease = QrVerificationService.NewId();
        var thirdIp = new IPAddress(Guid.NewGuid().ToByteArray());
        await service.AcquireConnectionAsync(thirdLease, thirdIp);
        try
        {
            await Error("TOO_MANY_REQUESTS", () => service.CreateAsync(thirdLease, new(Guid.NewGuid(), "ru", PublicKey(), ""), key));
        }
        finally { await service.ReleaseAsync(thirdLease, thirdIp, null); }
        await service.ReleaseAsync(first.Lease, first.Ip, first.Payload);
        await service.ReleaseAsync(second.Lease, second.Ip, second.Payload);
        for (var n = 0; n < 3; n++)
        {
            var next = await CreateAsync(key);
            await service.ReleaseAsync(next.Lease, next.Ip, next.Payload);
        }
        thirdLease = QrVerificationService.NewId();
        await service.AcquireConnectionAsync(thirdLease, thirdIp);
        try { await Error("TOO_MANY_REQUESTS", () => service.CreateAsync(thirdLease, new(Guid.NewGuid(), "en", PublicKey(), ""), key)); }
        finally { await service.ReleaseAsync(thirdLease, thirdIp, null); }
    }

    [Fact]
    public void CryptoEnvelopeValidationRejectsInvalidSizesVersionsAndLowOrderKeys()
    {
        var valid = new QrApprovalRequest(QrVerificationService.NewId(), PublicKey(), Envelope());
        QrVerificationService.ValidateApproval(valid);
        foreach (var malformed in new[]
        {
            valid with { RecipientPublicKey = Convert.ToBase64String(new byte[32]) },
            valid with { RecipientPublicKey = "not base64" },
            valid with { DeviceTransfer = valid.DeviceTransfer with { SenderPublicKey = Convert.ToBase64String(new byte[32]) } },
            valid with { DeviceTransfer = valid.DeviceTransfer with { Nonce = Convert.ToBase64String(new byte[16]) } },
            valid with { DeviceTransfer = valid.DeviceTransfer with { Tag = "" } },
            valid with { DeviceTransfer = valid.DeviceTransfer with { EncryptedMasterKey = Convert.ToBase64String(new byte[16]) } },
            valid with { DeviceTransfer = valid.DeviceTransfer with { CryptoVersion = "unknown" } }
        }) Assert.Equal("BAD_REQUEST", Assert.Throws<BackendException>(() => QrVerificationService.ValidateApproval(malformed)).Code);
    }
}
