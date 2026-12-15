import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:frontend/features/login/services/recovery_key.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  const userId = '11111111-1111-4111-8111-111111111111';
  const sid = '22222222-2222-4222-8222-222222222222';
  const storage = FlutterSecureStorage();

  Future<void> signIn() async {
    final dpop = DPoPService(scope: 'recovery-error-test');
    await dpop.initialize();
    final claims = base64UrlEncode(utf8.encode(jsonEncode({
      'sub': userId,
      'sid': sid,
      'cnf': {'jkt': await dpop.thumbprint},
      'exp': DateTime.now().millisecondsSinceEpoch ~/ 1000 + 300,
    }))).replaceAll('=', '');
    await QrSessionStore.save(QrSession.fromAuthentication({
      'access_token': 'e30.$claims.synthetic',
      'refresh_token': 'synthetic-refresh',
      'token_type': 'DPoP',
      'user_id': userId,
      'session_id': sid,
      'session_expires_at': DateTime.now().toUtc().add(const Duration(days: 1)).toIso8601String(),
    }, dpopScope: 'recovery-error-test', authBase: ApiConfig.qrAuthBase));
  }

  for (final owner in <String?>[null, 'another-account']) {
    test('recovery reports account guard without replacing a key, owner=$owner', () async {
      FlutterSecureStorage.setMockInitialValues({
        'master_key': base64Encode(List.filled(32, 7)),
        if (owner != null) 'master_key_account_v1': owner,
      });
      await signIn();
      final before = await storage.readAll();
      await http.runWithClient(() async {
        await expectLater(
          RecoveryKeyFlowService.createRecoveryKey(password: 'Synthetic@123Test'),
          throwsA(isA<ApiException>().having(
            (e) => e.backendCode,
            'safe account error',
            owner == null ? 'RECOVERY_KEY_ACCOUNT_UNBOUND' : 'RECOVERY_KEY_ACCOUNT_MISMATCH',
          )),
        );
      }, () => MockClient((_) async {
        fail('Account conflict must not send a recovery payload');
      }));
      expect(await storage.readAll(), before);
    });
  }

  test('valid password with no session reports the session stage', () async {
    FlutterSecureStorage.setMockInitialValues({});
    await expectLater(
      RecoveryKeyFlowService.createRecoveryKey(password: 'Synthetic@123Test'),
      throwsA(isA<ApiException>().having(
        (e) => e.backendCode, 'stage', 'RECOVERY_SESSION_INVALID',
      )),
    );
    expect(await storage.readAll(), isEmpty);
  });
}
