import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/features/login/models/login.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/login.dart';

class PhoneLoginService {
  LoginService? _login;
  String? _phone;
  String? _challenge;
  DateTime? _expiresAt;
  bool _busy = false;

  Future<void> sendCode({required String phone, required String language}) async {
    if (_busy) throw ApiException(message: 'A request is already in progress.');
    _busy = true;
    _challenge = null;
    try {
      if (!RegExp(r'^\+[1-9][0-9]{6,14}$').hasMatch(phone)) {
        throw const FormatException();
      }
      final login = await LoginService.prepare();
      final response = await LoginService.request(
        url: ApiConfig.loginPhone,
        dpop: login.dpop,
        data: {'phone': phone, 'device_id': login.deviceId},
      );
      final ttl = response['expires_in'];
      if (ttl is! int || ttl < 1 || ttl > 600) throw const FormatException();
      _login = login;
      _phone = phone;
      _challenge = qrUuid(response['challenge_id']);
      _expiresAt = DateTime.now().add(Duration(seconds: ttl));
    } on ApiException {
      rethrow;
    } catch (_) {
      throw ApiException(message: 'Phone verification could not be started.');
    } finally {
      _busy = false;
    }
  }

  Future<LoginResponse> verifyCode({
    required String phone,
    required String code,
    required String language,
  }) async {
    if (_busy) throw ApiException(message: 'A request is already in progress.');
    final login = _login;
    if (login == null || _challenge == null || phone != _phone ||
        _expiresAt == null || !_expiresAt!.isAfter(DateTime.now()) ||
        !RegExp(r'^[0-9]{4,6}$').hasMatch(code)) {
      throw ApiException(message: 'Request a new phone verification code.');
    }
    _busy = true;
    try {
      final response = await LoginService.request(
        url: ApiConfig.loginPhoneVerify,
        dpop: login.dpop,
        data: {
          'challenge_id': _challenge,
          'phone': phone,
          'device_id': login.deviceId,
          'code': code,
          'language': language == 'ru' ? 'ru' : 'en',
        },
      );
      _challenge = null;
      return await login.complete(response);
    } on ApiException catch (e) {
      if (e.backendCode != 'AUTH_INVALID_CODE') _challenge = null;
      rethrow;
    } finally {
      _busy = false;
    }
  }
}
