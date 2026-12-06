using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Configuration;
using Shared.Configuration.Extensions;
using Shared.Configuration.Options;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.PostgreSQL;
using ShardManagementService.Services;

EnvLoader.Load();
var builder = Host.CreateApplicationBuilder();

// Configuration
builder.Services.AddDatabaseConfiguration(builder.Configuration, "platform_db");

var managerPassword = builder.Configuration["SHARD_MANAGER_PASSWORD"];

if (string.IsNullOrWhiteSpace(managerPassword))
{
    throw new InvalidOperationException("SHARD_MANAGER_PASSWORD is required.");
}

builder.Services.PostConfigure<DatabaseOptions>(
    "platform_db",
    options =>
    {
        options.UserName = "lifeops_shard_manager";
        options.Password = managerPassword;
    });

// Infrastructure
builder.Services.AddPostgres("platform_db");

var identityShards = builder.Configuration["IDENTITY_SHARDS"]?
                         .Split(
                             ',',
                             StringSplitOptions.RemoveEmptyEntries |
                             StringSplitOptions.TrimEntries)
                         .Select(key => key.ToLowerInvariant())
                         .Distinct()
                         .ToArray()
                     ?? [];

if (identityShards.Length == 0)
{
    throw new InvalidOperationException("IDENTITY_SHARDS is required.");
}

foreach (var connectionKey in identityShards)
{
    builder.Services.AddDatabaseConfiguration(builder.Configuration, "identity_db", connectionKey);
    builder.Services.PostConfigure<DatabaseOptions>(connectionKey, options =>
    {
        options.UserName = "lifeops_shard_manager";
        options.Password = managerPassword;
    });
    builder.Services.AddPostgres(connectionKey);
}

// Services
using var host = builder.Build();
var postgres = host.Services.GetRequiredKeyedService<IPostgresConnectionProvider>("platform_db");
var planner = new BucketMigrationPlanner(postgres);

// Commands
if (args.Length == 2 &&
    args[0] == "fence" &&
    long.TryParse(args[1], out var id))
{
    var fencer = new BucketMigrationFencer(host.Services);
    await fencer.FenceAsync(id);
    Console.WriteLine($"Migration {id}: fencing completed.");
    return;
}

if (args.Length == 2 &&
    args[0] == "copy" &&
    long.TryParse(args[1], out var copyId))
{
    var copier = new BucketDataCopier(host.Services);
    await copier.CopyAsync(copyId);
    Console.WriteLine($"Migration {copyId}: copying completed.");
    return;
}

if (args.Length == 2 &&
    args[0] == "cutover" &&
    long.TryParse(args[1], out var cutoverId))
{
    var cutover = new BucketMigrationCutover(host.Services);
    await cutover.CutoverAsync(cutoverId);
    Console.WriteLine($"Migration {cutoverId}: cutover completed.");
    return;
}

if (args.Length == 2 &&
    args[0] == "cleanup" &&
    long.TryParse(args[1], out var cleanupId))
{
    var cleanup = new BucketMigrationCleanup(host.Services);
    await cleanup.CleanupAsync(cleanupId);
    Console.WriteLine($"Migration {cleanupId}: cleanup completed.");
    return;
}

if (args.Length == 3 &&
    args[0] == "migrate" &&
    short.TryParse(args[1], out var migrateBucketId) &&
    migrateBucketId is >= 0 and <= 1023)
{
    var executor = new BucketMigrationExecutor(host.Services);
    await executor.MigrateAsync(migrateBucketId, args[2]);
    return;
}

if (args.Length == 2 &&
    args[0] == "resume" &&
    long.TryParse(args[1], out var resumeId))
{
    var executor = new BucketMigrationExecutor(host.Services);
    await executor.ResumeAsync(resumeId);
    return;
}

if (args.Length != 3 ||
    args[0] != "plan" ||
    !short.TryParse(args[1], out var bucketId) ||
    bucketId is < 0 or > 1023)
{
    Console.WriteLine("Usage: plan <bucket_id> <target_shard>");
    return;
}

var migrationId = await planner.PlanAsync(
    "identity",
    bucketId,
    args[2]);

Console.WriteLine($"Migration {migrationId} planned.");