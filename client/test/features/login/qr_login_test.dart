import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:cryptography/cryptography.dart' as crypto;
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/qr_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

const storage = FlutterSecureStorage();
const userId = '11111111-1111-4111-8111-111111111111';
const sessionId = '22222222-2222-4222-8222-222222222222';
const deviceId = '33333333-3333-4333-8333-333333333333';
const bob = '5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb';
String url64(List<int> data) => base64UrlEncode(data).replaceAll('=', '');
Map<String, dynamic> jwtPart(String jwt, int i) =>
    jsonDecode(
          utf8.decode(base64Url.decode(base64Url.normalize(jwt.split('.')[i]))),
        )
        as Map<String, dynamic>;
Map<String, dynamic> vector() =>
    jsonDecode(File('../back/tests/qr_transfer_vector.json').readAsStringSync())
        as Map<String, dynamic>;
Map<String, dynamic> payload(String thumbprint) => {
  'challenge_id': url64(List.filled(32, 3)),
  'device_id': deviceId,
  'jkt': thumbprint,
  'recipient_public_key': vector()['recipient_public_key'],
  'crypto_version': qrCryptoVersion,
};
Map<String, dynamic> authentication(String thumbprint) => {
  'access_token':
      '${url64(utf8.encode('{"alg":"ML-DSA-65"}'))}.'
      '${url64(utf8.encode(jsonEncode({
        'sub': userId,
        'sid': sessionId,
        'cnf': {'jkt': thumbprint},
        'exp': DateTime.now().millisecondsSinceEpoch ~/ 1000 + 300,
      })))}.synthetic',
  'refresh_token': url64(List.filled(64, 4)),
  'token_type': 'DPoP',
  'user_id': userId,
  'session_id': sessionId,
  'session_expires_at': DateTime.now()
      .toUtc()
      .add(const Duration(days: 1))
      .toIso8601String(),
  'recovery_key': null,
};
Future<String> initThumbprint(Map<String, dynamic> init) async {
  final jwk = jwtPart(init['dpop'] as String, 0)['jwk'] as Map;
  return url64(
    (await crypto.Sha256().hash(
      utf8.encode(
        jsonEncode({
          'crv': jwk['crv'],
          'kty': jwk['kty'],
          'x': jwk['x'],
          'y': jwk['y'],
        }),
      ),
    )).bytes,
  );
}

void challenge(
  WebSocket socket,
  String thumbprint, {
  int ttl = 120,
  Map<String, dynamic>? qr,
}) => socket.add(
  jsonEncode({
    'type': 'challenge',
    'expires_in': ttl,
    'qr_payload': qr ?? payload(thumbprint),
  }),
);
void authenticated(
  WebSocket socket,
  String thumbprint, {
  Map<String, dynamic>? envelope,
}) => socket.add(
  jsonEncode({
    'type': 'authenticated',
    'authentication': authentication(thumbprint),
    'device_transfer': envelope ?? vector()['device_transfer'],
  }),
);

class SocketServer {
  final HttpServer server;
  final sockets = <WebSocket>[];
  final requests = <HttpRequest>[];
  final frames = <Map<String, dynamic>>[];
  final closed = Completer<void>();
  final failures = <Object>[];
  SocketServer._(this.server);
  String get base => 'http://127.0.0.1:${server.port}/gateway';
  String get wsBase => 'ws://127.0.0.1:${server.port}/gateway';
  static Future<SocketServer> start(
    Future<void> Function(WebSocket, Map<String, dynamic>) onInit,
  ) async {
    final self = SocketServer._(
      await HttpServer.bind(InternetAddress.loopbackIPv4, 0),
    );
    self.server.listen((request) async {
      self.requests.add(request);
      try {
        final socket = await WebSocketTransformer.upgrade(request);
        self.sockets.add(socket);
        socket.listen(
          (event) async {
            try {
              final init = jsonDecode(event as String) as Map<String, dynamic>;
              self.frames.add(init);
              await onInit(socket, init);
            } catch (error) {
              self.failures.add(error);
              await socket.close();
            }
          },
          onDone: () {
            if (!self.closed.isCompleted) self.closed.complete();
          },
        );
      } catch (error) {
        self.failures.add(error);
      }
    });
    addTearDown(() async {
      for (final socket in self.sockets) {
        await socket.close();
      }
      await self.server.close(force: true);
      expect(self.failures, isEmpty);
    });
    return self;
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  setUp(() {
    FlutterSecureStorage.setMockInitialValues({
      'device_id': deviceId,
      'user_private_key': base64Encode(
        List.generate(
          bob.length ~/ 2,
          (i) => int.parse(bob.substring(i * 2, i * 2 + 2), radix: 16),
        ),
      ),
    });
  });

  test(
    'one WS initialization; exact challenge JSON; import before session commit',
    () async {
      final server = await SocketServer.start((socket, init) async {
        final thumbprint = await initThumbprint(init);
        challenge(socket, thumbprint);
        authenticated(socket, thumbprint);
      });
      QrChallenge? displayed;
      final attempt = QrLoginService(
        authBase: server.base,
        wsBase: server.wsBase,
      );
      final result = await attempt.login(
        language: 'ru',
        onChallenge: (value) {
          displayed = value;
          expect(
            QrPayload.scan(value.code).toJson(),
            payload(value.payload.thumbprint),
          );
        },
      );
      expect(result.userId, userId);
      expect(displayed!.expiresIn, inInclusiveRange(118, 120));
      expect(server.frames, hasLength(1));
      final init = server.frames.single;
      expect(init.keys.toSet(), {
        'device_id',
        'language',
        'recipient_public_key',
        'dpop',
      });
      expect(init['device_id'], deviceId);
      expect(init['language'], 'ru');
      expect(init['recipient_public_key'], vector()['recipient_public_key']);
      final claims = jwtPart(init['dpop'] as String, 1);
      expect(claims['htu'], '${server.base}/auth/qr');
      expect(claims['htm'], 'GET');
      expect(claims.containsKey('ath'), isFalse);
      expect(server.requests.single.uri.toString(), '/gateway/auth/qr');
      expect(
        await storage.read(key: 'master_key'),
        base64Encode(List.generate(32, (i) => i)),
      );
      expect(await storage.read(key: 'master_key_account_v1'), userId);
      final persisted = await QrSessionStore.read();
      expect(persisted!.toJson(), result.toJson());
      expect(persisted.dpopScope, 'qr-device:$deviceId');
      expect(await storage.read(key: 'session'), isNull);
      final signing = DPoPService(scope: persisted.dpopScope);
      result.checkBinding(await signing.thumbprint);
      await expectLater(
        attempt.login(language: 'en', onChallenge: (_) {}),
        throwsStateError,
      );
      await server.closed.future.timeout(const Duration(seconds: 3));
    },
  );

  test(
    'WebSocket connection and HTTP approval use independent bases',
    () async {
      const apiBase = 'https://api.example/api/v1';
      final server = await SocketServer.start((socket, init) async {
        final thumbprint = await initThumbprint(init);
        challenge(socket, thumbprint);
        authenticated(socket, thumbprint);
      });
      final session = await QrLoginService(
        authBase: apiBase,
        wsBase: server.wsBase,
      ).login(language: 'en', onChallenge: (_) {});
      expect(session.authBase, apiBase);
      expect(
        jwtPart(server.frames.single['dpop'] as String, 1)['htu'],
        '${server.base}/auth/qr',
      );
      var requests = 0;
      await QrApprovalService(
        authBase: apiBase,
        httpClient: () => MockClient((request) async {
          requests++;
          expect(request.url.toString(), '$apiBase/auth/qr/approve');
          expect(
            jwtPart(request.headers['DPoP']!, 1)['htu'],
            '$apiBase/auth/qr/approve',
          );
          return http.Response('', 204);
        }),
      ).approve(
        payload: QrPayload.fromJson(
          payload(await initThumbprint(server.frames.single)),
        ),
        session: session,
      );
      expect(requests, 1);
      expect(
        () => QrLoginService.endpoint(apiBase, '/auth/qr', webSocket: true),
        throwsStateError,
      );
      expect(
        () => QrLoginService.endpoint(server.wsBase, '/auth/qr/approve'),
        throwsStateError,
      );
    },
  );

  for (final failure in [
    'different master',
    'different account',
    'bad tag',
    'wrong binding',
  ]) {
    test(
      '$failure: no credential commit; preserve keys; revoke issued session with DPoP',
      () async {
        final existing = base64Encode(List.filled(32, 97));
        if (failure == 'different master' || failure == 'different account') {
          await storage.write(key: 'master_key', value: existing);
          await storage.write(
            key: 'master_key_account_v1',
            value: failure == 'different account' ? deviceId : userId,
          );
        }
        final server = await SocketServer.start((socket, init) async {
          final thumbprint = await initThumbprint(init);
          challenge(socket, thumbprint);
          authenticated(
            socket,
            failure == 'wrong binding' ? url64(List.filled(32, 7)) : thumbprint,
            envelope: {
              ...vector()['device_transfer'] as Map<String, dynamic>,
              if (failure == 'bad tag') 'tag': base64Encode(List.filled(16, 0)),
            },
          );
        });
        final requests = <http.Request>[];
        final attempt = QrLoginService(
          authBase: server.base,
          wsBase: server.wsBase,
          httpClient: () => MockClient((r) async {
            requests.add(r);
            return http.Response('', 204);
          }),
        );
        await expectLater(
          attempt.login(language: 'en', onChallenge: (_) {}),
          throwsA(
            isA<ApiException>().having(
              (e) => e.originalError,
              'sanitized',
              isNull,
            ),
          ),
        );
        expect(await QrSessionStore.read(), isNull);
        expect(
          await storage.read(key: 'master_key'),
          failure.startsWith('different') ? existing : isNull,
        );
        final revoke = requests.single;
        expect(revoke.url.toString(), '${server.base}/auth/logout');
        expect(revoke.headers['Authorization'], startsWith('DPoP '));
        final proof = jwtPart(revoke.headers['DPoP']!, 1);
        expect(proof['htm'], 'POST');
        expect(
          proof['ath'],
          url64(
            (await crypto.Sha256().hash(
              ascii.encode(revoke.headers['Authorization']!.substring(5)),
            )).bytes,
          ),
        );
        expect(revoke.body, isEmpty);
      },
    );
  }

  for (final failure in [
    'wrong recipient',
    'wrong jkt',
    'duplicate',
    'expired',
    'binary',
    'bad json',
    'server error',
  ]) {
    test('$failure frames close socket without importing keys', () async {
      final server = await SocketServer.start((socket, init) async {
        final thumbprint = await initThumbprint(init);
        switch (failure) {
          case 'wrong recipient':
            challenge(
              socket,
              thumbprint,
              qr: {
                ...payload(thumbprint),
                'recipient_public_key':
                    (vector()['device_transfer'] as Map)['sender_public_key'],
              },
            );
          case 'wrong jkt':
            challenge(
              socket,
              thumbprint,
              qr: {...payload(thumbprint), 'jkt': url64(List.filled(32, 7))},
            );
          case 'duplicate':
            challenge(socket, thumbprint);
            challenge(socket, thumbprint);
          case 'expired':
            challenge(socket, thumbprint, ttl: 1);
          case 'binary':
            socket.add(Uint8List(5));
          case 'bad json':
            socket.add('{');
          case 'server error':
            socket.add(
              jsonEncode({
                'type': 'error',
                'error': {'code': 'TOO_MANY_REQUESTS'},
              }),
            );
        }
      });
      await expectLater(
        QrLoginService(
          authBase: server.base,
          wsBase: server.wsBase,
        ).login(language: 'en', onChallenge: (_) {}),
        throwsA(isA<ApiException>()),
      );
      await server.closed.future.timeout(const Duration(seconds: 3));
      expect(await CryptoService.hasKey, isFalse);
      expect(await QrSessionStore.read(), isNull);
    });
  }

  test(
    'cancellation closes live challenge; restart creates a new initialization',
    () async {
      final shown = Completer<void>();
      final server = await SocketServer.start((socket, init) async {
        challenge(socket, await initThumbprint(init));
      });
      final attempt = QrLoginService(
        authBase: server.base,
        wsBase: server.wsBase,
      );
      final pending = attempt.login(
        language: 'en',
        onChallenge: (_) => shown.complete(),
      );
      final expectation = expectLater(pending, throwsA(isA<ApiException>()));
      await shown.future;
      await attempt.close();
      await expectation;
      await server.closed.future.timeout(const Duration(seconds: 3));
      final next = QrLoginService(authBase: server.base, wsBase: server.wsBase);
      final pendingNext = next.login(
        language: 'en',
        onChallenge: (_) => unawaited(next.close()),
      );
      await expectLater(pendingNext, throwsA(isA<ApiException>()));
      expect(server.frames, hasLength(2));
      expect(
        jwtPart(server.frames[0]['dpop'] as String, 1)['jti'],
        isNot(jwtPart(server.frames[1]['dpop'] as String, 1)['jti']),
      );
      expect(await QrSessionStore.read(), isNull);
    },
  );

  test('existing legacy session is not overwritten or connected', () async {
    await storage.write(key: 'session', value: 'legacy');
    var connects = 0;
    final attempt = QrLoginService(
      connect: (_) {
        connects++;
        throw StateError('unreachable');
      },
    );
    await expectLater(
      attempt.login(language: 'en', onChallenge: (_) {}),
      throwsA(
        isA<ApiException>().having(
          (e) => e.backendCode,
          'stage',
          'QR_SESSION_EXISTS',
        ),
      ),
    );
    expect(connects, 0);
    expect(await storage.read(key: 'session'), 'legacy');
  });

  test(
    'invalid stored QR session is reported without deleting credentials or keys',
    () async {
      const stored = 'invalid-session-data';
      await storage.write(key: 'qr_dpop_session_v1', value: stored);
      await storage.write(key: 'master_key', value: 'preserve-existing-master');
      await expectLater(
        QrSessionStore.read(),
        throwsA(
          isA<ApiException>()
              .having((e) => e.backendCode, 'code', 'QR_SESSION_INVALID')
              .having(
                (e) => e.originalError,
                'no sensitive decoder input',
                isNull,
              ),
        ),
      );
      await expectLater(
        QrSessionStore.ensureEmpty(),
        throwsA(
          isA<ApiException>().having(
            (e) => e.backendCode,
            'code',
            'QR_SESSION_EXISTS',
          ),
        ),
      );
      expect(await storage.read(key: 'qr_dpop_session_v1'), stored);
      expect(await storage.read(key: 'master_key'), 'preserve-existing-master');
    },
  );

  test(
    'explicit legacy reset removes only session and preserves every key',
    () async {
      final dpop = DPoPService(scope: 'legacy-reset-test');
      await dpop.initialize();
      final thumbprint = await dpop.thumbprint;
      await KeyPairService.getOrGenerate();
      await storage.write(
        key: 'master_key',
        value: base64Encode(List.filled(32, 7)),
      );
      await storage.write(key: 'master_key_account_v1', value: userId);
      await storage.write(key: 'session', value: 'legacy-session');
      final expected = (await storage.readAll())..remove('session');
      await QrSessionStore.clearLegacySession();
      expect(await storage.readAll(), expected);
      expect(await dpop.thumbprint, thumbprint);
      await QrSessionStore.clearLegacySession();
      expect(await storage.readAll(), expected);
      await QrSessionStore.ensureEmpty();
    },
  );

  test(
    'temporary legacy reset refuses to delete a modern QR session',
    () async {
      await storage.write(
        key: 'qr_dpop_session_v1',
        value: 'protected-QR-session',
      );
      await storage.write(key: 'session', value: 'legacy-session');
      final expected = await storage.readAll();
      await expectLater(
        QrSessionStore.clearLegacySession(),
        throwsA(
          isA<ApiException>().having(
            (e) => e.backendCode,
            'code',
            'QR_SESSION_EXISTS',
          ),
        ),
      );
      expect(await storage.readAll(), expected);
    },
  );

  for (final stage in ['configuration', 'device key', 'connection']) {
    test(
      'safe failure stage: $stage, without storage mutation or error contents',
      () async {
        const sensitive = 'DO_NOT_EXPOSE_PRIVATE_DATA';
        if (stage == 'device key') {
          await storage.write(key: 'user_private_key', value: sensitive);
        }
        final attempt = QrLoginService(
          wsBase: stage == 'configuration'
              ? 'http://127.0.0.1:5049'
              : 'ws://127.0.0.1:5049',
          connect: (_) => throw StateError(sensitive),
        );
        final expected = {
          'configuration': 'QR_CONFIGURATION_INVALID',
          'device key': 'QR_DEVICE_KEY_FAILED',
          'connection': 'QR_CONNECTION_FAILED',
        }[stage];
        await expectLater(
          attempt.login(language: 'ru', onChallenge: (_) {}),
          throwsA(
            isA<ApiException>()
                .having((e) => e.backendCode, 'stage', expected)
                .having((e) => e.originalError, 'no original exception', isNull)
                .having(
                  (e) => e.toString(),
                  'no sensitive contents',
                  isNot(contains(sensitive)),
                ),
          ),
        );
        expect(await storage.read(key: 'master_key'), isNull);
        expect(await QrSessionStore.read(), isNull);
        if (stage == 'device key') {
          expect(await storage.read(key: 'user_private_key'), sensitive);
        }
      },
    );
  }

  test(
    'approval sends only encrypted contract, resource DPoP and existing account key',
    () async {
      final dpop = DPoPService(scope: 'approval-test');
      await dpop.initialize();
      final thumbprint = await dpop.thumbprint;
      final session = QrSession.fromAuthentication(
        authentication(thumbprint),
        dpopScope: 'approval-test',
        authBase: 'https://auth.example/gateway',
      );
      final qr = QrPayload.fromJson(payload(thumbprint));
      await CryptoService.importMasterKeyFromDevice(
        envelope: EcdhEncryptResult.fromJson(
          vector()['device_transfer'] as Map<String, dynamic>,
        ),
        accountId: userId,
      );
      final before = await storage.readAll();
      var requests = 0;
      final service = QrApprovalService(
        authBase: session.authBase,
        httpClient: () => MockClient((r) async {
          requests++;
          expect(r.url.toString(), '${session.authBase}/auth/qr/approve');
          expect(r.method, 'POST');
          expect(r.headers['Authorization'], 'DPoP ${session.accessToken}');
          final claims = jwtPart(r.headers['DPoP']!, 1);
          expect(claims['htu'], r.url.toString());
          expect(
            claims['ath'],
            url64(
              (await crypto.Sha256().hash(
                ascii.encode(session.accessToken),
              )).bytes,
            ),
          );
          final body = jsonDecode(r.body) as Map<String, dynamic>;
          expect(body.keys.toSet(), {
            'challenge_id',
            'recipient_public_key',
            'device_transfer',
          });
          expect(body['recipient_public_key'], qr.recipientPublicKey);
          final envelope = EcdhEncryptResult.fromJson(
            body['device_transfer'] as Map<String, dynamic>,
          );
          final decrypted = await KeyPairService.decryptForSender(
            ciphertextB64: envelope.ciphertextB64,
            nonceB64: envelope.nonceB64,
            tagB64: envelope.tagB64,
            senderPubKeyB64: envelope.senderPubKeyB64,
          );
          expect(decrypted, List.generate(32, (i) => i));
          expect(r.body, isNot(contains(base64Encode(decrypted))));
          return http.Response('', 204);
        }),
      );
      expect(requests, 0); // Nothing sent by construction/scanning.
      await service.approve(payload: qr, session: session);
      expect(requests, 1);
      expect(await storage.readAll(), before);
    },
  );

  test(
    'approval never regenerates absent DPoP key or guesses legacy master ownership',
    () async {
      final dpop = DPoPService(scope: 'other-scope');
      await dpop.initialize();
      final thumbprint = await dpop.thumbprint;
      final session = QrSession.fromAuthentication(
        authentication(thumbprint),
        dpopScope: 'missing-scope',
        authBase: 'https://auth.example',
      );
      final before = await storage.readAll();
      final service = QrApprovalService(
        authBase: session.authBase,
        httpClient: () => throw StateError('must not send'),
      );
      await expectLater(
        service.approve(
          payload: QrPayload.fromJson(payload(thumbprint)),
          session: session,
        ),
        throwsStateError,
      );
      expect(await storage.readAll(), before);
      final validSession = QrSession.fromAuthentication(
        authentication(thumbprint),
        dpopScope: 'other-scope',
        authBase: session.authBase,
      );
      await storage.write(
        key: 'master_key',
        value: base64Encode(List.filled(32, 5)),
      );
      await expectLater(
        service.approve(
          payload: QrPayload.fromJson(payload(thumbprint)),
          session: validSession,
        ),
        throwsStateError,
      );
      expect(await storage.read(key: 'master_key_account_v1'), isNull);
    },
  );

  test(
    'untrusted QR input cannot choose destination, algorithm or recipient point',
    () {
      final thumbprint = url64(List.filled(32, 1));
      for (final input in [
        'https://evil.example/approve?token=secret',
        jsonEncode({...payload(thumbprint), 'url': 'https://evil.example'}),
        jsonEncode({...payload(thumbprint), 'crypto_version': 'v2'}),
        jsonEncode({
          ...payload(thumbprint),
          'recipient_public_key': base64Encode(List.filled(32, 0)),
        }),
        jsonEncode({...payload(thumbprint), 'challenge_id': '$thumbprint='}),
        'x' * 4097,
      ]) {
        expect(() => QrPayload.scan(input), throwsFormatException);
      }
      expect(
        () => QrLoginService.endpoint('http://auth.example', '/auth/qr'),
        throwsStateError,
      );
      expect(
        () => QrLoginService.endpoint(
          'https://auth.example/?secret=1',
          '/auth/qr',
        ),
        throwsStateError,
      );
    },
  );

  test(
    'identical bound master survives successful login; existing QR session cannot be replaced',
    () async {
      final master = base64Encode(List.generate(32, (i) => i));
      await storage.write(key: 'master_key', value: master);
      await storage.write(key: 'master_key_account_v1', value: userId);
      final server = await SocketServer.start((socket, init) async {
        final thumbprint = await initThumbprint(init);
        challenge(socket, thumbprint);
        authenticated(socket, thumbprint);
      });
      final session = await QrLoginService(
        authBase: server.base,
        wsBase: server.wsBase,
      ).login(language: 'en', onChallenge: (_) {});
      expect(await storage.read(key: 'master_key'), master);
      await expectLater(
        QrLoginService(
          authBase: server.base,
          wsBase: server.wsBase,
        ).login(language: 'en', onChallenge: (_) {}),
        throwsA(isA<ApiException>()),
      );
      expect(server.frames, hasLength(1));
      expect((await QrSessionStore.read())!.toJson(), session.toJson());
    },
  );

  test(
    'authentication before challenge is rejected and issued credentials revoked',
    () async {
      final server = await SocketServer.start((socket, init) async {
        authenticated(socket, await initThumbprint(init));
      });
      var revokes = 0;
      await expectLater(
        QrLoginService(
          authBase: server.base,
          wsBase: server.wsBase,
          httpClient: () => MockClient((r) async {
            revokes++;
            return http.Response('', 204);
          }),
        ).login(language: 'en', onChallenge: (_) {}),
        throwsA(isA<ApiException>()),
      );
      expect(revokes, 1);
      expect(await CryptoService.hasKey, isFalse);
      expect(await QrSessionStore.read(), isNull);
    },
  );

  for (final networkFailure in [false, true]) {
    test(
      'approval ${networkFailure ? 'network uncertainty' : '403'} never retries or mutates keys/session',
      () async {
        final dpop = DPoPService(scope: 'approval-test');
        await dpop.initialize();
        final thumbprint = await dpop.thumbprint;
        final session = QrSession.fromAuthentication(
          authentication(thumbprint),
          dpopScope: 'approval-test',
          authBase: 'https://auth.example',
        );
        await CryptoService.importMasterKeyFromDevice(
          envelope: EcdhEncryptResult.fromJson(
            vector()['device_transfer'] as Map<String, dynamic>,
          ),
          accountId: userId,
        );
        await QrSessionStore.save(session);
        final before = await storage.readAll();
        var requests = 0;
        final service = QrApprovalService(
          authBase: session.authBase,
          httpClient: () => MockClient((r) async {
            requests++;
            if (networkFailure) throw StateError('sensitive transport details');
            return http.Response('{"error":{"code":"FORBIDDEN"}}', 403);
          }),
        );
        await expectLater(
          service.approve(
            payload: QrPayload.fromJson(payload(thumbprint)),
            session: session,
          ),
          throwsA(
            isA<ApiException>()
                .having(
                  (e) => e.toString(),
                  'no details',
                  isNot(contains('sensitive')),
                )
                .having(
                  (e) => e.backendCode,
                  'code',
                  networkFailure ? isNull : 'FORBIDDEN',
                ),
          ),
        );
        expect(requests, 1);
        expect(await storage.readAll(), before);
      },
    );
  }
}
