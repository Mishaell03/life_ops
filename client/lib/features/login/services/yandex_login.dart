import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/features/login/models/login.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:url_launcher/url_launcher.dart';

class YandexLoginService {
  static const _storage = FlutterSecureStorage();
  static const _pendingKey = 'yandex_login_pending_v1';
  static bool _busy = false;
  static Completer<void>? _opening;

  static String get _platform {
    if (kIsWeb) return 'web';
    return switch (defaultTargetPlatform) {
      TargetPlatform.android => 'android',
      TargetPlatform.iOS => 'ios',
      TargetPlatform.macOS => 'macos',
      TargetPlatform.windows => 'windows',
      TargetPlatform.linux => 'linux',
      _ => throw const FormatException('Unsupported platform'),
    };
  }

  static bool isAppCallback(Uri uri) =>
      uri.scheme == 'lifeops' && uri.host == 'login' &&
      uri.path == '/yandex' && !uri.hasPort &&
      uri.userInfo.isEmpty && !uri.hasFragment;

  static Future<void> start({required String language}) async {
    if (_busy) return;
    _busy = true;
    final opening = _opening = Completer<void>();
    var failureCode = 'YANDEX_PREPARE_FAILED';
    try {
      final login = await LoginService.prepare();
      failureCode = 'YANDEX_REQUEST_FAILED';
      final response = await LoginService.request(
        url: ApiConfig.loginYandex,
        dpop: login.dpop,
        data: {
          'device_id': login.deviceId,
          'platform': _platform,
          'language': language == 'ru' ? 'ru' : 'en',
        },
      );
      failureCode = 'YANDEX_AUTHORIZATION_INVALID';
      final uri = Uri.parse(response['authorization_url'] as String);
      final ttl = response['expires_in'];
      final query = uri.queryParameters;
      final state = query['state'];
      final redirect = Uri.parse(query['redirect_uri'] ?? '');
      if (uri.scheme != 'https' || uri.host != 'oauth.yandex.ru' ||
          uri.path != '/authorize' || uri.userInfo.isNotEmpty ||
          uri.hasPort || uri.hasFragment ||
          uri.queryParametersAll.values.any((values) => values.length != 1) ||
          query['response_type'] != 'code' ||
          query['code_challenge_method'] != 'S256' ||
          query['client_id'] == null ||
          state == null || !RegExp(r'^[A-Za-z0-9_-]{43}$').hasMatch(state) ||
          ttl is! int || ttl < 1 || ttl > 600 ||
          redirect.userInfo.isNotEmpty || redirect.hasFragment ||
          (kIsWeb
              ? redirect.origin != Uri.base.origin || redirect.path != '/login/yandex'
              : !isAppCallback(redirect) || redirect.hasQuery)) {
        throw const FormatException('Invalid Yandex authorization');
      }
      // Не сохраняем code, PKCE verifier или URL с пользовательскими данными.
      failureCode = 'YANDEX_STATE_SAVE_FAILED';
      await _storage.write(key: _pendingKey, value: jsonEncode({
        'device_id': login.deviceId,
        'dpop_scope': login.scope,
        'state': state,
        'redirect_uri': redirect.toString(),
        'auth_base': ApiConfig.qrAuthBase,
        'expires_at': DateTime.now().add(Duration(seconds: ttl)).toIso8601String(),
      }));
      failureCode = 'YANDEX_BROWSER_FAILED';
      if (!await launchUrl(uri, mode: LaunchMode.externalApplication)) {
        await _storage.delete(key: _pendingKey);
        throw ApiException(
          message: 'Yandex could not be opened.', backendCode: failureCode,
        );
      }
    } on ApiException catch (e) {
      throw ApiException(
        message: e.message,
        backendCode: e.backendCode ?? failureCode,
        statusCode: e.statusCode,
      );
    } catch (_) {
      throw ApiException(
        message: 'Yandex authorization could not be started.',
        backendCode: failureCode,
      );
    } finally {
      _busy = false;
      _opening = null;
      opening.complete();
    }
  }

  static Future<LoginResponse> callback(Uri uri) async {
    // Browser launch and a fast app callback may finish in either order.
    final opening = _opening;
    if (opening != null) await opening.future;
    if (_busy) throw ApiException(message: 'Authorization is already in progress.');
    _busy = true;
    try {
      await QrSessionStore.ensureEmpty();
      final value = await _storage.read(key: _pendingKey);
      if (value == null) throw const FormatException();
      final pending = jsonDecode(value) as Map<String, dynamic>;
      final redirect = Uri.parse(pending['redirect_uri'] as String);
      final device = qrUuid(pending['device_id']);
      final scope = pending['dpop_scope'] as String;
      final query = uri.queryParameters;
      if (pending['auth_base'] != ApiConfig.qrAuthBase ||
          scope != 'login-device:$device' ||
          !DateTime.parse(pending['expires_at'] as String).isAfter(DateTime.now()) ||
          uri.scheme != redirect.scheme || uri.host != redirect.host ||
          uri.port != redirect.port || uri.path != redirect.path ||
          uri.userInfo.isNotEmpty || uri.hasFragment ||
          uri.queryParametersAll.values.any((values) => values.length != 1) ||
          query['state'] != pending['state'] ||
          redirect.queryParameters.entries.any((e) => query[e.key] != e.value)) {
        throw const FormatException();
      }
      // Совпавший callback одноразовый, в том числе при отказе пользователя.
      await _storage.delete(key: _pendingKey);
      final code = query['code'];
      if (query.containsKey('error') || code == null ||
          code.trim().isEmpty || code.length > 2048) {
        throw ApiException(message: 'Yandex authorization was cancelled.');
      }
      final login = LoginService(deviceId: device, dpop: DPoPService(scope: scope));
      // Не создаем новый ключ при возврате из браузера.
      final response = await LoginService.request(
        url: ApiConfig.loginYandexCallback,
        dpop: login.dpop,
        data: {'device_id': device, 'state': pending['state'], 'code': code},
      );
      return await login.complete(response);
    } on ApiException {
      rethrow;
    } catch (_) {
      throw ApiException(message: 'Start a new Yandex authorization.');
    } finally {
      _busy = false;
    }
  }
}
