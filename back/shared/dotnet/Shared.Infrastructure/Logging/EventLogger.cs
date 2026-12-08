using System.Diagnostics;
using Npgsql;
using NpgsqlTypes;
using Shared.Infrastructure.Logging.Models;
using Shared.Infrastructure.PostgreSQL;

namespace Shared.Infrastructure.Logging;

public sealed class EventLogger(
    IPostgresConnectionProvider postgres,
    string serviceName,
    string instanceId) : IEventLogger
{
    public async Task LogUserEventAsync(
        UserEvent userEvent,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
                           INSERT INTO public.user_event_logs (
                               user_id,
                               session_id,
                               event,
                               error_code,
                               service_name,
                               trace_id,
                               http_status_code,
                               ws_close_code,
                               request_method,
                               request_path,
                               ip_address,
                               country_code,
                               is_proxy,
                               device_id,
                               platform
                           )
                           VALUES (
                               @user_id,
                               @session_id,
                               @event,
                               @error_code,
                               @service_name,
                               @trace_id,
                               @http_status_code,
                               @ws_close_code,
                               @request_method,
                               @request_path,
                               @ip_address,
                               @country_code,
                               @is_proxy,
                               @device_id,
                               @platform
                           );
                           """;

        await using var connection = await postgres.OpenPrimaryConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);

        Add(command, "user_id", NpgsqlDbType.Uuid, userEvent.UserId);
        Add(command, "session_id", NpgsqlDbType.Uuid, userEvent.SessionId);
        Add(command, "event", NpgsqlDbType.Varchar, userEvent.Event);
        Add(command, "error_code", NpgsqlDbType.Varchar, userEvent.ErrorCode);
        Add(command, "service_name", NpgsqlDbType.Varchar, serviceName);
        Add(command, "trace_id", NpgsqlDbType.Varchar, ResolveTraceId(userEvent.TraceId));
        Add(command, "http_status_code", NpgsqlDbType.Smallint, userEvent.HttpStatusCode);
        Add(command, "ws_close_code", NpgsqlDbType.Smallint, userEvent.WsCloseCode);
        Add(command, "request_method", NpgsqlDbType.Varchar, userEvent.RequestMethod);
        Add(command, "request_path", NpgsqlDbType.Varchar, userEvent.RequestPath);
        Add(command, "ip_address", NpgsqlDbType.Inet, userEvent.IpAddress);
        Add(command, "country_code", NpgsqlDbType.Varchar, userEvent.CountryCode);
        Add(command, "is_proxy", NpgsqlDbType.Boolean, userEvent.IsProxy);
        Add(command, "device_id", NpgsqlDbType.Varchar, userEvent.DeviceId);
        Add(command, "platform", NpgsqlDbType.Varchar, userEvent.Platform);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task LogServerErrorAsync(
        ServerError error,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
                           INSERT INTO public.server_error_logs (
                               service_name,
                               instance_id,
                               trace_id,
                               error_code,
                               exception_type,
                               message,
                               stack_trace,
                               severity,
                               request_method,
                               request_path
                           )
                           VALUES (
                               @service_name,
                               @instance_id,
                               @trace_id,
                               @error_code,
                               @exception_type,
                               @message,
                               @stack_trace,
                               @severity,
                               @request_method,
                               @request_path
                           );
                           """;

        await using var connection = await postgres.OpenPrimaryConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);

        Add(command, "service_name", NpgsqlDbType.Varchar, serviceName);
        Add(command, "instance_id", NpgsqlDbType.Varchar, instanceId);
        Add(command, "trace_id", NpgsqlDbType.Varchar, ResolveTraceId(error.TraceId));
        Add(command, "error_code", NpgsqlDbType.Varchar, error.ErrorCode);
        Add(command, "exception_type", NpgsqlDbType.Varchar, error.ExceptionType);
        Add(command, "message", NpgsqlDbType.Text, error.Message);
        Add(command, "stack_trace", NpgsqlDbType.Text, error.StackTrace);
        Add(command, "severity", NpgsqlDbType.Varchar, error.Severity);
        Add(command, "request_method", NpgsqlDbType.Varchar, error.RequestMethod);
        Add(command, "request_path", NpgsqlDbType.Varchar, error.RequestPath);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string? ResolveTraceId(string? traceId)
    {
        return traceId ?? Activity.Current?.TraceId.ToString();
    }

    private static void Add(NpgsqlCommand command, string name, NpgsqlDbType type, object? value)
    {
        command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
    }
}