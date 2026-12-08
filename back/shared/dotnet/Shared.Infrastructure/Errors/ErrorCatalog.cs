using Npgsql;
using Shared.Infrastructure.PostgreSQL;

namespace Shared.Infrastructure.Errors;

public sealed class ErrorCatalog(
    IPostgresConnectionProvider postgres) : IErrorCatalog
{
    public async Task<BackendError?> GetAsync(
        string code,
        string language,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
                           SELECT
                               e.code,
                               e.http_status,
                               COALESCE(l.message, en.message)
                           FROM public.backend_errors e

                           LEFT JOIN public.backend_errors_localization l
                               ON l.code = e.code
                               AND l.language = @language

                           LEFT JOIN public.backend_errors_localization en
                               ON en.code = e.code
                               AND en.language = 'en'

                           WHERE e.code = @code;
                           """;

        await using var connection = await postgres.OpenPrimaryConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);

        command.Parameters.AddWithValue("code", code);
        command.Parameters.AddWithValue("language", language);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
            return null;

        if (reader.IsDBNull(2))
            return null;

        return new BackendError(
            reader.GetString(0),
            reader.GetInt32(1),
            reader.GetString(2));
    }
}