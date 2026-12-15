import 'dart:async';
import 'dart:convert';

import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/core/security/key_lock.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:http/http.dart' as http;
import 'package:web_socket_channel/web_socket_channel.dart';

/// One attempt, one socket, one initialization frame. Never resumes/retries a
/// challenge. No proofs, envelopes or credentials are included in exceptions.
class QrLoginService {
  final String authBase;
  final String wsBase;
  final WebSocketChannel Function(Uri) _connect;
  final http.Client Function() _httpClient;
  WebSocketChannel? _channel;
  final _cancelled = Completer<void>();
  bool _started = false;
  bool _completed = false;

  QrLoginService({
    String? authBase,
    String? wsBase,
    WebSocketChannel Function(Uri)? connect,
    http.Client Function()? httpClient,
  }) : authBase = authBase ?? ApiConfig.qrAuthBase,
       wsBase = wsBase ?? ApiConfig.qrWebSocketBase,
       _connect = connect ?? WebSocketChannel.connect,
       _httpClient = httpClient ?? http.Client.new;

  static Uri endpoint(String base, String path, {bool webSocket = false}) {
    final uri = Uri.parse('$base$path');
    final host = uri.host;
    if (base.endsWith('/') ||
        uri.userInfo.isNotEmpty ||
        uri.hasQuery ||
        uri.hasFragment ||
        host.isEmpty ||
        !(uri.scheme == (webSocket ? 'wss' : 'https') ||
            uri.scheme == (webSocket ? 'ws' : 'http') &&
                (host == 'localhost' ||
                    host == '127.0.0.1' ||
                    host == '::1'))) {
      throw StateError('AuthService requires a secure transport (or loopback)');
    }
    return uri;
  }

  void _checkActive() {
    if (_cancelled.isCompleted) throw StateError('QR login cancelled');
  }

  Future<T> _wait<T>(Future<T> operation, Duration timeout) => Future.any<T>([
    operation.timeout(timeout),
    _cancelled.future.then<T>((_) => throw StateError('QR login cancelled')),
  ]);

  Future<QrSession> login({
    required String language,
    required void Function(QrChallenge) onChallenge,
  }) async {
    if (_started) throw StateError('Start a new QR login attempt');
    _started = true;
    StreamIterator<dynamic>? incoming;
    QrSession? received;
    DPoPService? dpop;
    var failureCode = 'QR_SESSION_CHECK_FAILED';
    try {
      await QrSessionStore.ensureEmpty();
      failureCode = 'QR_CONFIGURATION_INVALID';
      final wsUri = endpoint(wsBase, '/auth/qr', webSocket: true);
      endpoint(authBase, '/auth/logout');
      failureCode = 'QR_DEVICE_KEY_FAILED';
      final device = await KeyLock.run(DeviceIdService.deviceId);
      final publicKey = await KeyPairService.getOrGenerate();
      final scope = 'qr-device:$device';
      failureCode = 'QR_DPOP_KEY_FAILED';
      dpop = DPoPService(scope: scope);
      await dpop.initialize();
      final thumbprint = await dpop.thumbprint;
      _checkActive();
      failureCode = 'QR_CONNECTION_FAILED';
      final channel = _channel = _connect(wsUri);
      // Subscribe immediately to observe handshake stream errors too.
      incoming = StreamIterator(channel.stream);
      await _wait(channel.ready, ApiConfig.timeoutConnect);
      _checkActive();
      failureCode = 'QR_PROOF_FAILED';
      final proof = await dpop.createWebSocketProof(uri: wsUri);
      _checkActive();
      channel.sink.add(
        jsonEncode({
          'device_id': device,
          'language': language == 'ru' ? 'ru' : 'en',
          'recipient_public_key': publicKey,
          'dpop': proof,
        }),
      );

      QrChallenge? challenge;
      final deadline = DateTime.now().add(const Duration(seconds: 135));
      failureCode = 'QR_RESPONSE_INVALID';
      while (true) {
        final until =
            challenge?.expiresAt ??
            DateTime.now().add(const Duration(seconds: 10));
        final expires = until.isBefore(deadline) ? until : deadline;
        final remaining = expires.difference(DateTime.now());
        if (remaining <= Duration.zero ||
            !await _wait(incoming.moveNext(), remaining)) {
          throw _error('AUTH_CODE_EXPIRED');
        }
        final raw = incoming.current;
        if (raw is! String || utf8.encode(raw).length > 32768) {
          throw _error('BAD_REQUEST');
        }
        final message = jsonDecode(raw) as Map<String, dynamic>;
        switch (message['type']) {
          case 'challenge':
            if (challenge != null) throw _error('BAD_REQUEST');
            final payload = QrPayload.fromJson(
              message['qr_payload'] as Map<String, dynamic>,
            );
            final ttl = message['expires_in'];
            if (ttl is! int ||
                ttl <= 0 ||
                ttl > 120 ||
                payload.deviceId != device ||
                payload.thumbprint != thumbprint ||
                payload.recipientPublicKey != publicKey) {
              throw _error('BAD_REQUEST');
            }
            challenge = QrChallenge(
              payload,
              DateTime.now().add(Duration(seconds: ttl)),
            );
            onChallenge(challenge);
          case 'authenticated':
            // Retain a well-shaped response for best-effort revocation even if
            // the challenge/order, binding or encrypted import is invalid.
            received = QrSession.fromAuthentication(
              message['authentication'] as Map<String, dynamic>,
              dpopScope: scope,
              authBase: authBase,
            );
            if (challenge == null || challenge.expiresIn <= 0) {
              throw _error('AUTH_CODE_EXPIRED');
            }
            received.checkBinding(thumbprint);
            final envelope = EcdhEncryptResult.fromJson(
              message['device_transfer'] as Map<String, dynamic>,
            );
            await KeyLock.run(() async {
              _checkActive();
              failureCode = 'QR_SESSION_CHECK_FAILED';
              await QrSessionStore.ensureEmpty();
              // Never clear a key. Import authenticates AEAD and refuses a
              // different existing key/account before any credential is saved.
              failureCode = 'QR_MASTER_KEY_IMPORT_FAILED';
              await CryptoService.importMasterKeyFromDevice(
                envelope: envelope,
                accountId: received!.userId,
              );
              _checkActive();
              failureCode = 'QR_SESSION_SAVE_FAILED';
              await QrSessionStore.save(received!);
              _checkActive();
              _completed = true;
            });
            return received;
          case 'error':
            final code = (message['error'] as Map)['code'];
            throw _error(
              code is String && RegExp(r'^[A-Z_]{1,64}$').hasMatch(code)
                  ? code
                  : 'SERVICE_UNAVAILABLE',
            );
          default:
            throw _error('BAD_REQUEST');
        }
      }
    } catch (error) {
      if (!_completed && received != null && dpop != null) {
        // No retries: an uncertain POST may already have committed server-side.
        try {
          await QrSessionStore.discard(received.sessionId);
        } catch (_) {
          /* Still attempt server revocation after a storage failure. */
        }
        await _revoke(received, dpop);
      }
      // Only a fixed stage code is exposed, never exception contents, tokens,
      // storage values or keys. In particular, do not rotate keys on failure.
      if (error is ApiException) rethrow;
      throw _error(
        _cancelled.isCompleted
            ? 'QR_CANCELLED'
            : error is TimeoutException && failureCode == 'QR_RESPONSE_INVALID'
            ? 'AUTH_CODE_EXPIRED'
            : failureCode,
      );
    } finally {
      await _closeSocket();
      await incoming?.cancel();
    }
  }

  Future<void> _revoke(QrSession session, DPoPService dpop) async {
    final client = _httpClient();
    try {
      final uri = endpoint(authBase, '/auth/logout');
      final proof = await dpop.createProof(
        method: 'POST',
        uri: uri,
        accessToken: session.accessToken,
      );
      await client
          .post(
            uri,
            headers: {
              'Authorization': 'DPoP ${session.accessToken}',
              'DPoP': proof,
            },
          )
          .timeout(const Duration(seconds: 3));
    } catch (_) {
      /* Best effort only; credentials are never used locally. */
    } finally {
      client.close();
    }
  }

  Future<void> _closeSocket() async {
    final channel = _channel;
    _channel = null;
    try {
      await channel?.sink.close(1000).timeout(const Duration(seconds: 2));
    } catch (_) {
      /* Already closed or failed handshake. */
    }
  }

  Future<void> close() async {
    if (!_cancelled.isCompleted) _cancelled.complete();
    await _closeSocket();
  }

  static ApiException _error(String code) => ApiException(
    message: 'QR authentication could not be completed. Start a new QR code.',
    backendCode: code,
  );
}

class QrApprovalService {
  final String authBase;
  final http.Client Function() _httpClient;
  QrApprovalService({String? authBase, http.Client Function()? httpClient})
    : authBase = authBase ?? ApiConfig.qrAuthBase,
      _httpClient = httpClient ?? http.Client.new;

  /// Called ONLY after explicit confirmation, not directly by the scanner.
  Future<void> approve({
    required QrPayload payload,
    required QrSession session,
  }) async {
    if (session.authBase != authBase ||
        !session.expiresAt.isAfter(DateTime.now())) {
      throw StateError('Current bound AuthService session required');
    }
    final uri = QrLoginService.endpoint(authBase, '/auth/qr/approve');
    final dpop = DPoPService(scope: session.dpopScope);
    // Deliberately no initialize(): never generate a replacement session key.
    session.checkBinding(await dpop.thumbprint);
    final envelope = await CryptoService.exportMasterKeyForDevice(
      recipientPubKeyB64: payload.recipientPublicKey,
      accountId: session.userId,
    );
    final body = jsonEncode({
      'challenge_id': payload.challengeId,
      'recipient_public_key': payload.recipientPublicKey,
      'device_transfer': envelope.toJson(),
    });
    if (utf8.encode(body).length > 4096) {
      throw StateError('QR approval too large');
    }
    final proof = await dpop.createProof(
      method: 'POST',
      uri: uri,
      accessToken: session.accessToken,
    );
    final client = _httpClient();
    try {
      final response = await client
          .post(
            uri,
            headers: {
              'Content-Type': 'application/json',
              'Accept': 'application/json',
              'Authorization': 'DPoP ${session.accessToken}',
              'DPoP': proof,
            },
            body: body,
          )
          .timeout(ApiConfig.timeout);
      if (response.statusCode != 204) {
        String? code;
        try {
          final value = (jsonDecode(response.body) as Map)['error']['code'];
          if (value is String && RegExp(r'^[A-Z_]{1,64}$').hasMatch(value)) {
            code = value;
          }
        } catch (_) {
          /* No response details are surfaced. */
        }
        throw ApiException(
          message: 'Device transfer was not approved.',
          statusCode: response.statusCode,
          backendCode: code,
        );
      }
    } on ApiException {
      rethrow;
    } catch (_) {
      throw ApiException(
        message: 'Approval result is uncertain. Scan a new QR code.',
      );
    } finally {
      client.close();
    }
  }
}
