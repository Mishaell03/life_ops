import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/features/login/services/login.dart';
import 'package:frontend/features/login/services/phone_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:frontend/features/login/services/telegram_login.dart';
import 'package:frontend/features/login/services/yandex_login.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

const _storage = FlutterSecureStorage();
const _user = '11111111-1111-4111-8111-111111111111';
const _session = '22222222-2222-4222-8222-222222222222';
const _device = '33333333-3333-4333-8333-333333333333';

String _url64(List<int> value) => base64UrlEncode(value).replaceAll('=', '');
Map<String, dynamic> _claims(String jwt) => jsonDecode(utf8.decode(
  base64Url.decode(base64Url.normalize(jwt.split('.')[1])),
)) as Map<String, dynamic>;

Map<String, dynamic> _authentication(String thumbprint) => {
  'access_token': '${_url64(utf8.encode('{"alg":"ML-DSA-65"}'))}.'
      '${_url64(utf8.encode(jsonEncode({
        'sub': _user,
        'sid': _session,
        'cnf': {'jkt': thumbprint},
        'exp': DateTime.now().millisecondsSinceEpoch ~/ 1000 + 300,
      })))}.synthetic',
  'refresh_token': _url64(List.filled(64, 4)),
  'token_type': 'DPoP',
  'user_id': _user,
  'session_id': _session,
  'session_expires_at': DateTime.now().toUtc()
      .add(const Duration(days: 1)).toIso8601String(),
  'recovery_key': null,
};

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  setUp(() {
    FlutterSecureStorage.setMockInitialValues({'device_id': _device});
  });

  test('Telegram bot payload is UUID network bytes plus DPoP thumbprint', () async {
    final login = await LoginService.prepare();
    final url = Uri.parse(await TelegramLoginService.botUrl());
    final payload = url.queryParameters['start']!;
    expect(payload.length, 64);
    final bytes = base64Url.decode(payload);
    expect(bytes.take(16).toList(), [
      0x33, 0x33, 0x33, 0x33, 0x33, 0x33, 0x43, 0x33,
      0x83, 0x33, 0x33, 0x33, 0x33, 0x33, 0x33, 0x33,
    ]);
    expect(_url64(bytes.sublist(16)), await login.dpop.thumbprint);
    expect(await _storage.read(key: 'user_private_key'), isNull);
  });

  test('Telegram sends the current contract and stores bound credentials', () async {
    final login = await LoginService.prepare();
    final master = base64Encode(List.generate(32, (i) => i));
    await _storage.write(key: 'master_key', value: master);
    await _storage.write(key: 'master_key_account_v1', value: 'old-account');
    await _storage.write(key: 'session', value: 'legacy');
    await _storage.write(key: 'qr_dpop_session_v1', value: 'old-credentials');
    var requests = 0;
    await http.runWithClient(() async {
      final response = await TelegramLoginFlowService.sendCode(code: '0012', language: 'ru');
      expect(response.isNewAccount, isTrue);
    }, () => MockClient((request) async {
      requests++;
      expect(request.url.toString(), ApiConfig.loginTg);
      expect(request.url.path.endsWith('/auth/telegram'), isTrue);
      expect(jsonDecode(request.body), {
        'device_id': _device, 'code': '0012', 'language': 'ru',
      });
      final claims = _claims(request.headers['DPoP']!);
      expect(claims['htm'], 'POST');
      expect(claims['htu'], ApiConfig.loginTg);
      expect(claims.containsKey('ath'), isFalse);
      expect(request.headers.containsKey('Authorization'), isFalse);
      expect(request.followRedirects, isFalse);
      expect(await _storage.read(key: 'qr_dpop_session_v1'), 'old-credentials');
      return http.Response(jsonEncode(_authentication(await login.dpop.thumbprint)), 200);
    }));
    expect(requests, 1);
    expect((await QrSessionStore.read())!.dpopScope, login.scope);
    expect(await _storage.read(key: 'session'), isNull);
    expect(await _storage.read(key: 'master_key'), isNull);
    expect(await _storage.read(key: 'master_key_account_v1'), isNull);
  });

  test('Phone retains challenge, device and signing key between requests', () async {
    await _storage.write(key: 'qr_dpop_session_v1', value: 'old-credentials');
    final login = await LoginService.prepare();
    final service = PhoneLoginService();
    final proofs = <Map<String, dynamic>>[];
    await http.runWithClient(() async {
      await service.sendCode(phone: '+79991234567', language: 'ru');
      await service.verifyCode(phone: '+79991234567', code: '0000', language: 'ru');
    }, () => MockClient((request) async {
      proofs.add(_claims(request.headers['DPoP']!));
      if (request.url.toString() == ApiConfig.loginPhone) {
        expect(await _storage.read(key: 'qr_dpop_session_v1'), 'old-credentials');
        expect(jsonDecode(request.body), {'phone': '+79991234567', 'device_id': _device});
        return http.Response(jsonEncode({'challenge_id': _session, 'expires_in': 300}), 200);
      }
      expect(request.url.toString(), ApiConfig.loginPhoneVerify);
      expect(jsonDecode(request.body), {
        'challenge_id': _session, 'phone': '+79991234567',
        'device_id': _device, 'code': '0000', 'language': 'ru',
      });
      return http.Response(jsonEncode(_authentication(await login.dpop.thumbprint)), 200);
    }));
    expect(proofs.map((p) => p['htu']), [ApiConfig.loginPhone, ApiConfig.loginPhoneVerify]);
    expect(proofs[0]['jti'], isNot(proofs[1]['jti']));
    expect((await QrSessionStore.read())!.dpopScope, login.scope);
  });

  test('Yandex preserves backend errors without writing pending state', () async {
    await _storage.write(key: 'qr_dpop_session_v1', value: 'old-credentials');
    await _storage.write(key: 'master_key', value: 'old-master');
    await http.runWithClient(() async {
      await expectLater(
        YandexLoginService.start(language: 'ru'),
        throwsA(isA<ApiException>().having(
          (e) => e.backendCode, 'backendCode', 'SERVICE_UNAVAILABLE',
        )),
      );
    }, () => MockClient((request) async {
      expect(request.url.toString(), ApiConfig.loginYandex);
      return http.Response(jsonEncode({
        'error': {'code': 'SERVICE_UNAVAILABLE'},
      }), 503);
    }));
    expect(await _storage.read(key: 'yandex_login_pending_v1'), isNull);
    expect(await _storage.read(key: 'qr_dpop_session_v1'), 'old-credentials');
    expect(await _storage.read(key: 'master_key'), 'old-master');
  });

  test('Yandex reports an invalid authorization URL without leaking it', () async {
    await http.runWithClient(() async {
      await expectLater(
        YandexLoginService.start(language: 'ru'),
        throwsA(isA<ApiException>()
            .having((e) => e.backendCode, 'backendCode', 'YANDEX_AUTHORIZATION_INVALID')
            .having((e) => e.toString(), 'message', isNot(contains('secret-state')))),
      );
    }, () => MockClient((_) async => http.Response(jsonEncode({
      'authorization_url': 'https://other.example/authorize?state=secret-state',
      'expires_in': 600,
    }), 200)));
    expect(await _storage.read(key: 'yandex_login_pending_v1'), isNull);
    expect(await QrSessionStore.read(), isNull);
  });

  test('Yandex verifies retained state and consumes the callback only once', () async {
    final login = await LoginService.prepare();
    final state = _url64(List.filled(32, 7));
    final pending = jsonEncode({
      'device_id': _device,
      'dpop_scope': login.scope,
      'state': state,
      'redirect_uri': 'lifeops://login/yandex',
      'auth_base': ApiConfig.qrAuthBase,
      'expires_at': DateTime.now().add(const Duration(minutes: 5)).toIso8601String(),
    });
    await _storage.write(key: 'yandex_login_pending_v1', value: pending);
    await _storage.write(key: 'qr_dpop_session_v1', value: 'old-credentials');
    await expectLater(
      YandexLoginService.callback(Uri.parse('lifeops://login/yandex?state=wrong&code=code')),
      throwsA(isA<ApiException>()),
    );
    expect(await _storage.read(key: 'yandex_login_pending_v1'), pending);
    expect(await _storage.read(key: 'qr_dpop_session_v1'), 'old-credentials');
    var requests = 0;
    await http.runWithClient(() async {
      await YandexLoginService.callback(Uri.parse('lifeops://login/yandex?state=$state&code=code'));
    }, () => MockClient((request) async {
      requests++;
      expect(request.url.toString(), ApiConfig.loginYandexCallback);
      expect(jsonDecode(request.body), {'device_id': _device, 'state': state, 'code': 'code'});
      expect(_claims(request.headers['DPoP']!)['htu'], ApiConfig.loginYandexCallback);
      expect(await _storage.read(key: 'yandex_login_pending_v1'), isNull);
      return http.Response(jsonEncode(_authentication(await login.dpop.thumbprint)), 200);
    }));
    expect(requests, 1);
    await expectLater(
      YandexLoginService.callback(Uri.parse('lifeops://login/yandex?state=$state&code=code')),
      throwsA(isA<ApiException>()),
    );
    expect(YandexLoginService.isAppCallback(Uri.parse('lifeops://login/yandex')), isTrue);
    expect(YandexLoginService.isAppCallback(Uri.parse('lifeops://other/yandex')), isFalse);
    expect(YandexLoginService.isAppCallback(Uri.parse('https://login/yandex')), isFalse);
  });
}
