using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace AuthService.Repositories;

public sealed record AppVersion(string Version, bool ForceUpdate, string? ReleaseNotes);

public sealed class AppVersionRepository([FromKeyedServices("platform_db")] IPostgresConnectionProvider postgres)
{
    public async Task<AppVersion?> FindAsync(string platform, string version, CancellationToken ct)
    {
        // Force-update is an authorization decision: do not admit an obsolete client from a stale replica.
        await using var connection = await postgres.OpenPrimaryConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT app_version, is_force_update, user_release_notes FROM app_versions
            WHERE platform=@platform AND app_version=@version
            """, connection);
        command.Parameters.AddWithValue("platform", platform);
        command.Parameters.AddWithValue("version", version);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new(reader.GetString(0), reader.GetBoolean(1), reader.IsDBNull(2) ? null : reader.GetString(2)) : null;
    }
}
