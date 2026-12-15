import 'dart:convert';

import 'package:cryptography/cryptography.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:frontend/features/profile/services/profile.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

const storage = FlutterSecureStorage();
const userId = '11111111-1111-4111-8111-111111111111';
const firstId = '22222222-2222-4222-8222-222222222222';
const secondId = '33333333-3333-4333-8333-333333333333';
const scope = 'profile-test';

String url64(List<int> bytes) => base64UrlEncode(bytes).replaceAll('=', '');

Future<QrSession> session({String id = firstId, bool expiredAccess = false}) async {
  final dpop = DPoPService(scope: scope);
  await dpop.initialize();
  final claims = {
    'sub': userId,
    'sid': id,
    'cnf': {'jkt': await dpop.thumbprint},
    'exp': DateTime.now().millisecondsSinceEpoch ~/ 1000 + (expiredAccess ? -60 : 300),
  };
  // Synthetic response binding fixture, not a production JWT signature.
  return QrSession.fromAuthentication({
    'access_token': 'e30.${url64(utf8.encode(jsonEncode(claims)))}.synthetic',
    'refresh_token': 'synthetic-refresh',
    'token_type': 'DPoP',
    'user_id': userId,
    'session_id': id,
    'session_expires_at': DateTime.now().toUtc().add(const Duration(days: 1)).toIso8601String(),
  }, dpopScope: scope, authBase: ApiConfig.qrAuthBase);
}

Future<void> checkProof(http.Request request, QrSession credentials, String method) async {
  expect(request.method, method);
  expect(request.headers['Authorization'], 'DPoP ${credentials.accessToken}');
  expect(request.followRedirects, isFalse);
  final parts = request.headers['DPoP']!.split('.');
  final claims = jsonDecode(utf8.decode(base64Url.decode(base64Url.normalize(parts[1])))) as Map;
  expect(claims['htm'], method);
  expect(claims['htu'], request.url.toString());
  expect(claims['ath'], url64((await Sha256().hash(ascii.encode(credentials.accessToken))).bytes));
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  setUp(() {
    FlutterSecureStorage.setMockInitialValues({
      'master_key': 'existing-master',
      'master_key_account_v1': userId,
      'user_private_key': 'existing-x25519-private',
      'user_public_key': 'existing-x25519-public',
    });
  });

  for (final email in <String?>[null, 'user@example.com']) {
    test('profile reads current user with resource proof, email=$email', () async {
      final credentials = await session();
      await QrSessionStore.save(credentials);
      final before = await storage.readAll();
      await http.runWithClient(() async {
        final profile = await ProfileService.load();
        expect(profile.name, 'Ivan');
        expect(profile.phone, '+79991234567');
        expect(profile.email, email);
      }, () => MockClient((request) async {
        expect(request.url.toString(), ApiConfig.profile);
        await checkProof(request, credentials, 'GET');
        expect(request.body, isEmpty);
        return http.Response(jsonEncode({
          'name': 'Ivan',
          'phone': '+79991234567',
          if (email != null) 'email': email,
        }), 200);
      }));
      expect(await storage.readAll(), before);
    });
  }

  for (final status in [204, 401, 503]) {
    test('logout status $status resets master only when logout succeeds', () async {
      final credentials = await session(expiredAccess: status == 401);
      await QrSessionStore.save(credentials);
      final before = await storage.readAll();
      var requests = 0;
      await http.runWithClient(() async {
        if (status == 503) {
          await expectLater(ProfileService.logout(), throwsA(isA<ApiException>()));
        } else {
          await ProfileService.logout();
        }
      }, () => MockClient((request) async {
        requests++;
        expect(request.url.toString(), ApiConfig.logout);
        await checkProof(request, credentials, 'POST');
        expect(request.body, isEmpty);
        return http.Response('', status);
      }));
      expect(requests, 1);
      if (status != 503) {
        before.remove('qr_dpop_session_v1');
        before.remove('master_key');
        before.remove('master_key_account_v1');
      }
      expect(await storage.readAll(), before);
    });
  }

  test('logout does not remove a newer login committed during the request', () async {
    final old = await session();
    final newer = await session(id: secondId);
    await QrSessionStore.save(old);
    await http.runWithClient(() => ProfileService.logout(), () => MockClient((request) async {
      await QrSessionStore.save(newer);
      return http.Response('', 204);
    }));
    expect((await QrSessionStore.read())!.sessionId, secondId);
    expect(await storage.read(key: 'master_key'), 'existing-master');
  });

  test('explicit logout removes invalid credentials and master, not transport keys', () async {
    await storage.write(key: 'qr_dpop_session_v1', value: 'invalid-credentials');
    final before = await storage.readAll();
    await http.runWithClient(() => ProfileService.logout(), () => MockClient((_) async {
      fail('Invalid credentials cannot authorize a remote logout');
    }));
    before.remove('qr_dpop_session_v1');
    before.remove('master_key');
    before.remove('master_key_account_v1');
    expect(await storage.readAll(), before);
  });

  test('logout without a session also resets a leftover master', () async {
    final before = await storage.readAll();
    await ProfileService.logout();
    before.remove('master_key');
    before.remove('master_key_account_v1');
    expect(await storage.readAll(), before);
  });
}
