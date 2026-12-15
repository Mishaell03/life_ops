import 'dart:convert';

import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/core/security/key_lock.dart';
import 'package:frontend/features/login/models/login.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/qr_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:http/http.dart' as http;

// Одинаковые device_id и DPoP-ключ на всех шагах входа.
class LoginService {
  final String deviceId;
  final DPoPService dpop;

  const LoginService({required this.deviceId, required this.dpop});

  String get scope => 'login-device:$deviceId';

  static Future<LoginService> prepare() => KeyLock.run(() async {
    final id = await DeviceIdService.deviceId();
    final dpop = DPoPService(scope: 'login-device:$id');
    await dpop.initialize();
    return LoginService(deviceId: id, dpop: dpop);
  });

  static Future<Map<String, dynamic>> request({
    required String url,
    required DPoPService dpop,
    Map<String, dynamic>? data,
    QrSession? session,
    bool get = false,
    int status = 200,
  }) async {
    final client = http.Client();
    try {
      final uri = Uri.parse(url);
      final base = QrLoginService.endpoint(ApiConfig.qrAuthBase, '');
      if (uri.origin != base.origin ||
          uri.userInfo.isNotEmpty || uri.hasQuery || uri.hasFragment ||
          !uri.path.startsWith('${base.path}/')) {
        throw const FormatException('Invalid authentication endpoint');
      }
      final proof = await dpop.createProof(
        method: get ? 'GET' : 'POST',
        uri: uri,
        accessToken: session?.accessToken,
      );
      final headers = {
        'Accept': 'application/json',
        'Content-Type': 'application/json',
        'DPoP': proof,
        if (session != null) 'Authorization': 'DPoP ${session.accessToken}',
      };
      final request = http.Request(get ? 'GET' : 'POST', uri)
        ..followRedirects = false
        ..headers.addAll(headers);
      if (!get && data != null) request.body = jsonEncode(data);
      final response = await client.send(request).timeout(ApiConfig.timeout);
      final bytes = await response.stream.fold<List<int>>([], (bytes, part) {
        if (bytes.length + part.length > 32768) throw const FormatException();
        bytes.addAll(part);
        return bytes;
      }).timeout(ApiConfig.timeout);
      final body = utf8.decode(bytes);
      if (response.statusCode != status) {
        String? code;
        try {
          final value = (jsonDecode(body) as Map)['error']['code'];
          if (value is String && RegExp(r'^[A-Z_]{1,64}$').hasMatch(value)) {
            code = value;
          }
        } catch (_) {
          // Не показываем содержимое ответа с кодами и токенами.
        }
        throw ApiException(
          message: 'Authentication request failed.',
          statusCode: response.statusCode,
          backendCode: code,
        );
      }
      if (status == 204) return {};
      return jsonDecode(body) as Map<String, dynamic>;
    } on ApiException {
      rethrow;
    } catch (_) {
      throw ApiException(message: 'Authentication request could not be completed.');
    } finally {
      client.close();
    }
  }

  Future<LoginResponse> complete(Map<String, dynamic> json) async {
    QrSession? received;
    try {
      // Сначала проверяем credentials, чтобы отозвать их при ошибке recovery.
      received = QrSession.fromAuthentication(
        {...json, 'recovery_key': null},
        dpopScope: scope,
        authBase: ApiConfig.qrAuthBase,
      );
      received.checkBinding(await dpop.thumbprint);
      final response = LoginResponse.fromJson(
        json,
        dpopScope: scope,
        authBase: ApiConfig.qrAuthBase,
      );
      await KeyLock.run(() async {
        await CryptoService.resetForAuthentication();
        await QrSessionStore.save(response.session);
      });
      return response;
    } catch (_) {
      if (received != null) {
        try {
          await QrSessionStore.discard(received.sessionId);
        } catch (_) {
          // Отзыв на сервере нужен даже при недоступном локальном хранилище.
        }
        try {
          await request(
            url: '${ApiConfig.qrAuthBase}/auth/logout',
            dpop: dpop,
            session: received,
            status: 204,
          );
        } catch (_) {
          // Не повторяем вход после неизвестного результата.
        }
      }
      throw ApiException(message: 'Authentication response could not be saved.');
    }
  }

  static Future<QrSession> session() async {
    final session = await QrSessionStore.read();
    if (session == null || session.authBase != ApiConfig.qrAuthBase) {
      throw ApiException(message: 'An active session is required.');
    }
    session.checkBinding(await DPoPService(scope: session.dpopScope).thumbprint);
    return session;
  }
}
