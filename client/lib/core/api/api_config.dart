import 'package:flutter/services.dart';

class ApiConfig {
  static Map<String, String> _environment = {};
  static const _compiledBaseURL = String.fromEnvironment('AUTH_BASE_URL');
  static const _compiledBaseWS = String.fromEnvironment('AUTH_BASE_WS');

  // Public configuration only. Simple KEY=VALUE entries, without shell expansion.
  static Future<void> load({AssetBundle? bundle}) async {
    final source = await (bundle ?? rootBundle).loadString('.env');
    final values = <String, String>{};
    for (final raw in source.split('\n')) {
      final line = raw.trim();
      if (line.isEmpty || line.startsWith('#')) continue;
      final separator = line.indexOf('=');
      if (separator <= 0) throw const FormatException('Invalid .env entry');
      final key = line.substring(0, separator).trim();
      var value = line.substring(separator + 1).trim();
      if (!RegExp(r'^[A-Z_][A-Z0-9_]*$').hasMatch(key)) {
        throw const FormatException('Invalid .env key');
      }
      if (value.startsWith('"') || value.startsWith("'")) {
        if (value.length < 2 || !value.endsWith(value[0])) {
          throw const FormatException('Invalid .env quoted value');
        }
        value = value.substring(1, value.length - 1);
      }
      values[key] = value;
    }
    _environment = values;
  }

  static String get _baseURL => _compiledBaseURL.isNotEmpty
      ? _compiledBaseURL
      : _environment['AUTH_BASE_URL'] ?? 'http://127.0.0.1:8000/api/v1';
  static String get _baseWS => _compiledBaseWS.isNotEmpty
      ? _compiledBaseWS
      : _environment['AUTH_BASE_WS'] ?? 'ws://127.0.0.1:5049';
  static const timeout = Duration(seconds: 30);
  static const timeoutConnect = Duration(seconds: 10);
  static const uploadTimeout = Duration(minutes: 2);

  // внешние ссылки
  static const String bot = 'https://t.me/lifeops_servece_bot?start=';

  // Сессии
  static String get sessionDevice => '$_baseURL/session/device';
  static String get sessionBootstrap => '$_baseURL/session/bootstrap';
  static String get sessionRefresh => '$_baseURL/session/refresh';
  static String get profile => '$_baseURL/auth/profile';
  static String get logout => '$_baseURL/auth/logout';

  // Авторизация
  static String get loginTg => '$_baseURL/auth/telegram';
  static String get loginPhone => '$_baseURL/auth/start';
  static String get loginPhoneVerify => '$_baseURL/auth/verify';
  static String get loginYandex => '$_baseURL/auth/yandex';
  static String get loginYandexCallback => '$_baseURL/auth/yandex/callback';
  static String get qrAuthBase => _baseURL;
  static String get qrWebSocketBase => _baseWS;
  static String get loginQr => '$_baseWS/auth/qr';
  static String get loginQrTransfer => '$_baseURL/auth/qr/approve';

  // Ключи шифрования
  static String get recoveryKey => '$_baseURL/auth/recovery';
}
