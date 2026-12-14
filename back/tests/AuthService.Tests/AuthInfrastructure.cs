using System.Collections.Immutable;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shared.Configuration.Options;
using Shared.Infrastructure.Extensions;
using Shared.Infrastructure.PostgreSQL;
using Shared.Infrastructure.PostgreSQL.Sharding;
using Shared.Infrastructure.PostgreSQL.Sharding.Models;
using StackExchange.Redis;

namespace AuthService.Tests;

public sealed class RedisFactAttribute : FactAttribute
{
    public RedisFactAttribute()
    {
        if (!File.Exists(Environment.GetEnvironmentVariable("REDIS_SERVER_BIN")))
            Skip = "Set REDIS_SERVER_BIN for disposable Redis tests.";
    }
}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!File.Exists(Environment.GetEnvironmentVariable("REDIS_SERVER_BIN")) ||
            !File.Exists(Path.Combine(Environment.GetEnvironmentVariable("POSTGRES_TEST_BIN") ?? "", "initdb")))
            Skip = "Set REDIS_SERVER_BIN and POSTGRES_TEST_BIN for disposable Redis/PostgreSQL tests.";
    }
}

// Test-owned processes only. No existing server, credentials, database or .env is used.
public sealed class AuthInfrastructure : IAsyncLifetime
{
    private readonly bool _restricted;
    public AuthInfrastructure() { }
    internal AuthInfrastructure(bool restricted) => _restricted = restricted;
    private readonly List<TestConnections> _owners = [];
    private ServiceProvider? _ownerServices;
    public IShardRouter OwnerRouter { get; private set; } = null!;
    private readonly string _root = Path.Combine(System.IO.Directory.Exists("/tmp/opencode") ? "/tmp/opencode" : Path.GetTempPath(),
        "lifeops-auth-" + Guid.NewGuid().ToString("N"));
    private Process? _redisProcess;
    private Process? _postgresProcess;
    private ServiceProvider? _services;
    private bool _disposed;
    public ConnectionMultiplexer Redis { get; private set; } = null!;
    public TestConnections Directory { get; private set; } = null!;
    public TestConnections Platform { get; private set; } = null!;
    public TestConnections Events { get; private set; } = null!;
    public TestConnections[] Shards { get; private set; } = [];
    public IShardRouter Router { get; private set; } = null!;
    public Task<ConnectionMultiplexer> ConnectRedisAsync()
    {
        var options = new ConfigurationOptions { ConnectTimeout = 3000 };
        options.EndPoints.Add(new UnixDomainSocketEndPoint(Path.Combine(_root, "redis.sock")));
        return ConnectionMultiplexer.ConnectAsync(options);
    }
    public static string BackRoot
    {
        get
        {
            var path = new DirectoryInfo(AppContext.BaseDirectory);
            while (path is not null && !File.Exists(Path.Combine(path.FullName, "compose.yaml"))) path = path.Parent;
            return path?.FullName ?? throw new InvalidOperationException("Backend root not found.");
        }
    }

    public async Task InitializeAsync()
    {
        var binary = Environment.GetEnvironmentVariable("REDIS_SERVER_BIN");
        if (!File.Exists(binary)) return;
        System.IO.Directory.CreateDirectory(_root);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var socket = Path.Combine(_root, "redis.sock");
        _redisProcess = Start(binary!, "--port", "0", "--unixsocket", socket, "--save", "", "--appendonly", "no", "--dir", _root);
        await WaitForFile(socket);
        var options = new ConfigurationOptions { AllowAdmin = true, ConnectTimeout = 3000 };
        options.EndPoints.Add(new UnixDomainSocketEndPoint(socket));
        Redis = await ConnectionMultiplexer.ConnectAsync(options);

        var pg = Environment.GetEnvironmentVariable("POSTGRES_TEST_BIN");
        if (!File.Exists(Path.Combine(pg ?? "", "initdb"))) return;
        var data = Path.Combine(_root, "pg");
        using (var init = Start(Path.Combine(pg!, "initdb"), "-D", data, "-A", "trust", "-U", "lifeops_test", "--no-locale", "--encoding=UTF8"))
        {
            await init.WaitForExitAsync();
            if (init.ExitCode != 0) throw new InvalidOperationException("Disposable PostgreSQL initialization failed.");
        }
        _postgresProcess = Start(Path.Combine(pg!, "postgres"), "-D", data, "-k", _root, "-c", "listen_addresses=", "-p", "5432");
        await WaitForFile(Path.Combine(_root, ".s.PGSQL.5432"));
        var adminString = new NpgsqlConnectionStringBuilder
        {
            Host = _root, Port = 5432, Username = "lifeops_test", Database = "postgres", Pooling = false,
            Timeout = 5, CommandTimeout = 10
        };
        // Wait for readiness, not just socket creation.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var connection = new NpgsqlConnection(adminString.ConnectionString);
                await connection.OpenAsync();
                break;
            }
            catch (NpgsqlException) when (attempt < 50) { await Task.Delay(50); }
        }
        await using (var admin = new NpgsqlConnection(adminString.ConnectionString))
        {
            await admin.OpenAsync();
            foreach (var name in _restricted
                         ? new[] { "identity_directory_db", "identity_db", "platform_db", "events_db" }
                         : new[] { "directory_test", "identity_a", "identity_b", "platform_test", "events_test" })
                await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        }
        if (_restricted)
        {
            var info = new ProcessStartInfo(Path.Combine(pg!, "psql")) { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "-h", _root, "-U", "lifeops_test", "-d", "postgres", "-f",
                         Path.Combine(BackRoot, "infra/postgres/init/001_create_roles.sql") }) info.ArgumentList.Add(arg);
            info.Environment["DB_PASSWORD"] = Guid.NewGuid().ToString("N");
            info.Environment["SHARD_MANAGER_PASSWORD"] = Guid.NewGuid().ToString("N");
            using var bootstrap = Process.Start(info)!;
            var output = bootstrap.StandardOutput.ReadToEndAsync();
            var error = bootstrap.StandardError.ReadToEndAsync();
            await bootstrap.WaitForExitAsync();
            await output;
            if (bootstrap.ExitCode != 0) throw new InvalidOperationException(await error);
            await error;
        }
        TestConnections Source(string name)
        {
            adminString.Database = name;
            return new TestConnections(NpgsqlDataSource.Create(adminString.ConnectionString));
        }
        Directory = Source(_restricted ? "identity_directory_db" : "directory_test");
        Platform = Source(_restricted ? "platform_db" : "platform_test");
        Events = Source(_restricted ? "events_db" : "events_test");
        foreach (var file in new[] { "V1__app_versions.sql", "V2__errors.sql" })
            await Execute(Platform, await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/platform_db/migrations", file)));
        await Execute(Platform, await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/platform_db/seeds/R__errors.sql")));
        await Execute(Platform, await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/platform_db/seeds/R__app_versions.sql")));
        await Execute(Events, await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/events_db/migrations/V1__event_logs.sql")));
        if (_restricted)
            foreach (var file in new[] { "V3__shards.sql" })
                await Execute(Platform, await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/platform_db/migrations", file)));
        Shards = _restricted ? [Source("identity_db")] : [Source("identity_a"), Source("identity_b")];
        foreach (var file in new[] { "V1__user_directory.sql", "V2__providers.sql" })
            await Execute(Directory, await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/identity_directory_db/migrations", file)));
        await Execute(Directory, "INSERT INTO providers(code,name) VALUES ('ya','Yandex'),('tg','Telegram');");
        for (var index = 0; index < Shards.Length; index++)
        {
            foreach (var file in new[] { "V1__users.sql", "V2__sessions.sql", "V3__bucket_ownership.sql", "V4__bucket_copy_guard.sql", "V5__bucket_cleanup_guard.sql" })
                await Execute(Shards[index], await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/identity_db/migrations", file)));
            await Execute(Shards[index], $"INSERT INTO bucket_ownership(bucket_id,routing_epoch,status) SELECT n,1,'active' FROM generate_series({index * 512},{(_restricted ? 1023 : index * 512 + 511)}) n;");
        }

        if (_restricted)
        {
            var permissions = await File.ReadAllTextAsync(Path.Combine(BackRoot, "infra/postgres/shared/permissions/R__permissions.sql"));
            foreach (var source in new[] { Directory, Platform, Events, Shards[0] })
            {
                await Execute(source, permissions);
                _owners.Add(source);
            }
            var owners = new ServiceCollection();
            owners.AddLogging();
            owners.Configure<ShardingOptions>(o => o.MaxMapAge = 3600);
            owners.AddPostgresSharding("identity");
            owners.AddSingleton<IShardMapProvider>(new TestMap());
            owners.AddSingleton<IShardDataSourceRegistry>(new TestRegistry([Shards[0], Shards[0]]));
            _ownerServices = owners.BuildServiceProvider();
            OwnerRouter = _ownerServices.GetRequiredService<IShardRouter>();
            adminString.Username = "lifeops_auth";
            Directory = Source("identity_directory_db");
            Platform = Source("platform_db");
            Events = Source("events_db");
            var identity = Source("identity_db");
            Shards = [identity, identity];
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<ShardingOptions>(o => o.MaxMapAge = 3600);
        services.AddPostgresSharding("identity");
        // Use the real ShardRouter and SQL ownership guards, with a fixed two-shard test map.
        services.AddSingleton<IShardMapProvider>(new TestMap());
        services.AddSingleton<IShardDataSourceRegistry>(new TestRegistry(Shards));
        _services = services.BuildServiceProvider();
        Router = _services.GetRequiredService<IShardRouter>();
    }

    public static async Task Execute(TestConnections source, string sql)
    {
        await using var connection = await source.OpenPrimaryConnectionAsync();
        await new NpgsqlCommand(sql, connection).ExecuteNonQueryAsync();
    }

    private static Process Start(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        var process = Process.Start(info) ?? throw new InvalidOperationException("Unable to start disposable infrastructure.");
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private static async Task WaitForFile(string path)
    {
        for (var i = 0; i < 200; i++)
        {
            if (File.Exists(path)) return;
            await Task.Delay(50);
        }
        throw new TimeoutException("Disposable infrastructure startup timed out.");
    }

    public async Task DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_services is not null) await _services.DisposeAsync();
        if (_ownerServices is not null) await _ownerServices.DisposeAsync();
        foreach (var owner in _owners) await owner.DisposeAsync();
        if (Directory is not null) await Directory.DisposeAsync();
        if (Platform is not null) await Platform.DisposeAsync();
        if (Events is not null) await Events.DisposeAsync();
        foreach (var shard in Shards) await shard.DisposeAsync();
        if (Redis is not null) await Redis.DisposeAsync();
        foreach (var process in new[] { _postgresProcess, _redisProcess })
        {
            if (process is null) continue;
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            process.Dispose();
        }
        if (System.IO.Directory.Exists(_root)) System.IO.Directory.Delete(_root, recursive: true);
    }

    public sealed class TestConnections(NpgsqlDataSource source) : IPostgresConnectionProvider, IAsyncDisposable
    {
        public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(CancellationToken cancellationToken = default) => source.OpenConnectionAsync(cancellationToken);
        public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(CancellationToken cancellationToken = default) => source.OpenConnectionAsync(cancellationToken);
        public ValueTask DisposeAsync() => source.DisposeAsync();
    }

    private sealed class TestRegistry(TestConnections[] shards) : IShardDataSourceRegistry
    {
        public ValueTask<NpgsqlConnection> OpenPrimaryConnectionAsync(string connectionKey, CancellationToken cancellationToken = default) =>
            shards[connectionKey == "a" ? 0 : 1].OpenPrimaryConnectionAsync(cancellationToken);
        public ValueTask<NpgsqlConnection> OpenReplicaPreferredConnectionAsync(string connectionKey, CancellationToken cancellationToken = default) =>
            OpenPrimaryConnectionAsync(connectionKey, cancellationToken);
    }

    private sealed class TestMap : IShardMapProvider
    {
        private readonly ShardMap _map = new("identity", 1, DateTimeOffset.UtcNow,
            Enumerable.Range(0, 1024).Select(n => new ShardRoute((short)n, n < 512 ? 1 : 2, n < 512 ? "a" : "b", 1, false, "active")).ToImmutableArray());
        public ShardMap GetMap(string groupName) => groupName == "identity" ? _map : throw new ArgumentException("Unexpected shard group.");
        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RefreshIfCurrentAsync(ShardMap observedMap, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
