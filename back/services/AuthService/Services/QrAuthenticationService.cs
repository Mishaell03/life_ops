using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using AuthService.Models.Auth;
using AuthService.Repositories;
using AuthService.Verification;
using Microsoft.AspNetCore.Http.Extensions;
using Npgsql;
using Shared.Infrastructure.Errors;
using Shared.Infrastructure.Extensions;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;

namespace AuthService.Services;

public sealed class QrAuthenticationService
{
    private readonly QrVerificationService _verification;
    private readonly IConnectionMultiplexer _redis;
    private readonly DpopProofValidator _dpop;
    private readonly SessionRepository _sessions;
    private readonly AuthenticationService _authentication;
    private readonly HashSet<string> _origins;
    private readonly UserEventService? _events;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public QrAuthenticationService(QrVerificationService verification, IConnectionMultiplexer redis,
        DpopProofValidator dpop, SessionRepository sessions, AuthenticationService authentication, IConfiguration configuration,
        UserEventService? events = null)
    {
        _verification = verification;
        _redis = redis;
        _dpop = dpop;
        _sessions = sessions;
        _authentication = authentication;
        _events = events;
        _origins = new(StringComparer.Ordinal);
        foreach (var value in (configuration["AUTH_QR_ALLOWED_ORIGINS"] ?? "").Split(',',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
                uri.GetLeftPart(UriPartial.Authority) != value || !string.IsNullOrEmpty(uri.UserInfo) ||
                (uri.Scheme == "http" && !uri.IsLoopback))
                throw new InvalidOperationException("Invalid AUTH_QR_ALLOWED_ORIGINS.");
            _origins.Add(value);
        }
    }

    public async Task ApproveAsync(QrApprover approver, QrApprovalRequest request, CancellationToken ct)
    {
        QrVerificationService.ValidateApproval(request);
        if (approver.UserId == Guid.Empty || approver.SessionId == Guid.Empty || approver.Thumbprint.Length != 32)
            throw new BackendException("UNAUTHORIZED");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await _verification.LimitApprovalAsync(approver).WaitAsync(timeout.Token);
            if (!await _sessions.IsQrApproverAllowedAsync(approver, timeout.Token)) throw new BackendException("FORBIDDEN");
            timeout.Token.ThrowIfCancellationRequested();
            await _verification.ApproveAsync(approver, request).WaitAsync(timeout.Token);
        }
        catch (Exception e) when (InfrastructureFailure.IsTemporary(e, ct))
        {
            throw new BackendException("SERVICE_UNAVAILABLE");
        }
    }

    public async Task ConnectAsync(HttpContext context)
    {
        var origins = context.Request.Headers.Origin;
        if (origins.Count > 1 || origins.Count == 1 && !_origins.Contains(origins[0]!))
            throw new BackendException("FORBIDDEN");
        if (!context.WebSockets.IsWebSocketRequest || context.Request.QueryString.HasValue)
            throw new BackendException("BAD_REQUEST");

        var lease = QrVerificationService.NewId();
        var ip = context.Connection.RemoteIpAddress;
        QrPayload? payload = null;
        WebSocket? socket = null;
        ChannelMessageQueue? subscription = null;
        Task? incoming = null;
        Guid? attemptedSession = null;
        Guid? userId = null;
        var delivered = false;
        var releaseLease = true;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        lifetime.CancelAfter(TimeSpan.FromSeconds(QrVerificationService.ConnectionSeconds));
        using var receiveCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        using var challengeTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var connectionFailed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<ConnectionFailedEventArgs> onFailure = (_, _) => connectionFailed.TrySetResult();
        try
        {
            try { await _verification.AcquireConnectionAsync(lease, ip).WaitAsync(TimeSpan.FromSeconds(10), lifetime.Token); }
            catch (BackendException) { releaseLease = false; throw; } // A rejected admission created no lease.
            catch (Exception e) when (InfrastructureFailure.IsTemporary(e, context.RequestAborted)) { throw new BackendException("SERVICE_UNAVAILABLE"); }
            socket = await context.WebSockets.AcceptWebSocketAsync();
            using var initializationTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            initializationTimeout.CancelAfter(TimeSpan.FromSeconds(10));
            var initialization = await ReceiveInitializationAsync(socket, initializationTimeout.Token);
            if (initialization.DeviceId == Guid.Empty || initialization.Language is not ("en" or "ru") ||
                !QrVerificationService.ValidPublicKey(initialization.RecipientPublicKey)) throw new BackendException("BAD_REQUEST");
            // RFC 9449 htu is the HTTP(S) GET upgrade URI, not ws(s), with no query/fragment.
            var uri = UriHelper.BuildAbsolute(context.Request.Scheme, context.Request.Host, context.Request.PathBase, context.Request.Path);
            var thumbprint = await _dpop.ValidateForTokenEndpointAsync(initialization.Dpop, "GET", uri).WaitAsync(initializationTimeout.Token);
            if (thumbprint is null) throw new BackendException("AUTH_INVALID_DPOP_PROOF");
            payload = await _verification.CreateAsync(lease, initialization, thumbprint).WaitAsync(initializationTimeout.Token);
            if (_events is not null) await _events.WriteAsync(_events.Context(context, "QR_WS_CONNECTED", 101, device: payload.DeviceId.ToString("D")));
            _redis.ConnectionFailed += onFailure;
            // Subscribe first, then consult authoritative state. Approval before/during subscription cannot be missed.
            // Await acquisition itself so cleanup always owns a late subscription (Redis has its own async timeout).
            subscription = await _redis.GetSubscriber().SubscribeAsync(QrVerificationService.Channel(payload.ChallengeId));
            lifetime.Token.ThrowIfCancellationRequested();
            await SendAsync(socket, new { type = "challenge", qr_payload = payload, expires_in = QrVerificationService.TtlSeconds }, lifetime.Token);
            incoming = RejectAdditionalMessagesAsync(socket, receiveCancellation.Token);

            challengeTimeout.CancelAfter(TimeSpan.FromSeconds(QrVerificationService.TtlSeconds));
            QrApprovedChallenge? approved;
            while ((approved = await _verification.ConsumeAsync(lease, payload).WaitAsync(challengeTimeout.Token)) is null)
            {
                var notification = subscription.ReadAsync(challengeTimeout.Token).AsTask();
                var winner = await Task.WhenAny(notification, incoming, connectionFailed.Task);
                if (winner == incoming) { await incoming; throw new BackendException("BAD_REQUEST"); }
                if (winner == connectionFailed.Task) throw new BackendException("SERVICE_UNAVAILABLE");
                await notification;
            }
            if (incoming.IsCompleted) { await incoming; throw new BackendException("BAD_REQUEST"); }
            if (connectionFailed.Task.IsCompleted) throw new BackendException("SERVICE_UNAVAILABLE");
            lifetime.Token.ThrowIfCancellationRequested();
            attemptedSession = Guid.CreateVersion7();
            userId = approved.Approver.UserId;
            using var databaseTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            databaseTimeout.CancelAfter(TimeSpan.FromSeconds(10));
            // Consumption precedes SQL: even an unknown commit outcome is never retried for this challenge.
            var authentication = await _authentication.CreateQrSessionAsync(approved.Approver, attemptedSession.Value,
                initialization, thumbprint, ip, databaseTimeout.Token);
            if (incoming.IsCompleted) { await incoming; throw new BackendException("BAD_REQUEST"); }
            if (connectionFailed.Task.IsCompleted) throw new BackendException("SERVICE_UNAVAILABLE");
            await SendAsync(socket, new { type = "authenticated", authentication, device_transfer = approved.DeviceTransfer }, lifetime.Token);
            delivered = true;
            if (_events is not null) await _events.WriteAsync(_events.Context(context, "SUCCESS_QR_WS", 200,
                userId, attemptedSession, payload.DeviceId.ToString("D")));
            try { await CloseAsync(socket, incoming, WebSocketCloseStatus.NormalClosure, "complete"); }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException) { /* Delivery already succeeded. */ }
        }
        catch (Exception e) when (socket is not null)
        {
            // Never emit exception details, proofs, transfer material or credentials.
            var code = e is BackendException known ? known.Code :
                e is OperationCanceledException ? "AUTH_CODE_EXPIRED" :
                InfrastructureFailure.IsTemporary(e, context.RequestAborted) ? "SERVICE_UNAVAILABLE" : "INTERNAL_ERROR";
            var status = code switch { "SERVICE_UNAVAILABLE" => (short)503, "TOO_MANY_REQUESTS" => (short)429,
                "FORBIDDEN" => (short)403, "CONFLICT" => (short)409, "INTERNAL_ERROR" => (short)500, _ => (short)400 };
            if (_events is not null) await _events.WriteAsync(_events.Context(context, code, status,
                userId, attemptedSession, payload?.DeviceId.ToString("D"), error: code, wsClose: 1008));
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                if (socket.State == WebSocketState.Open)
                {
                    await SendAsync(socket, new { type = "error", error = new { code } }, timeout.Token);
                    await CloseAsync(socket, incoming, WebSocketCloseStatus.PolicyViolation, "restart");
                }
                else if (socket.State == WebSocketState.CloseReceived)
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "closed", timeout.Token);
            }
            catch (Exception) { /* Disconnected peer: cleanup below is still required. */ }
        }
        finally
        {
            _redis.ConnectionFailed -= onFailure;
            challengeTimeout.Cancel();
            receiveCancellation.Cancel();
            if (incoming is not null) { try { await incoming; } catch (Exception) { } }
            if (!delivered && attemptedSession.HasValue && userId.HasValue)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await _sessions.RevokeAsync(userId.Value, attemptedSession.Value, timeout.Token);
                }
                catch (Exception) { /* No retry after an unknown SQL outcome; session expires normally if cleanup fails. */ }
            }
            if (subscription is not null) { try { await subscription.UnsubscribeAsync().WaitAsync(TimeSpan.FromSeconds(2)); } catch (Exception) { } }
            if (releaseLease)
            {
                try { await _verification.ReleaseAsync(lease, ip, payload).WaitAsync(TimeSpan.FromSeconds(2)); } catch (Exception) { /* Bounded leases/TTL. */ }
            }
            var closeStatus = socket?.CloseStatus is { } close ? (short)close : delivered ? (short)1000 : (short)1008;
            socket?.Dispose();
            if (_events is not null && socket is not null) await _events.WriteAsync(_events.Context(context, "QR_WS_DISCONNECTED", 200,
                userId, attemptedSession, payload?.DeviceId.ToString("D"), wsClose: closeStatus));
        }
    }

    private static async Task<QrInitialization> ReceiveInitializationAsync(WebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var length = 0;
        WebSocketReceiveResult result;
        do
        {
            if (length == buffer.Length) throw new BackendException("BAD_REQUEST");
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length - length), ct);
            if (result.MessageType != WebSocketMessageType.Text) throw new BackendException("BAD_REQUEST");
            length += result.Count;
        } while (!result.EndOfMessage);
        try { return JsonSerializer.Deserialize<QrInitialization>(buffer.AsSpan(0, length), JsonOptions) ?? throw new BackendException("BAD_REQUEST"); }
        catch (JsonException) { throw new BackendException("BAD_REQUEST"); }
    }

    private static async Task RejectAdditionalMessagesAsync(WebSocket socket, CancellationToken ct)
    {
        var frame = await socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]), ct);
        // After initialization only a peer close is accepted. No commands/status polling on this connection.
        throw new BackendException(frame.MessageType == WebSocketMessageType.Close ? "AUTH_CODE_EXPIRED" : "BAD_REQUEST");
    }

    private static Task SendAsync(WebSocket socket, object message, CancellationToken ct) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(message)), WebSocketMessageType.Text, true, ct);

    private static async Task CloseAsync(WebSocket socket, Task? incoming, WebSocketCloseStatus status, string reason)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        if (incoming is not null && !incoming.IsCompleted)
        {
            await socket.CloseOutputAsync(status, reason, timeout.Token);
            try { await incoming.WaitAsync(timeout.Token); } catch (BackendException) { }
        }
        else await socket.CloseAsync(status, reason, timeout.Token);
    }
}
