import 'dart:convert';

import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/features/login/models/telegram_login.dart';
import 'package:frontend/features/login/services/login.dart';

class TelegramLoginService {
  static Future<String> botUrl() async {
    final login = await LoginService.prepare();
    final hex = login.deviceId.replaceAll('-', '');
    final device = List.generate(16, (i) =>
        int.parse(hex.substring(i * 2, i * 2 + 2), radix: 16));
    final thumbprint = await login.dpop.thumbprint;
    final payload = base64UrlEncode([
      ...device,
      ...base64Url.decode(base64Url.normalize(thumbprint)),
    ]).replaceAll('=', '');
    return ApiConfig.bot + payload;
  }

  static Future<TelegramLoginResponse> sendCode({
    required String code,
    required String language,
  }) async {
    final login = await LoginService.prepare();
    final response = await LoginService.request(
      url: ApiConfig.loginTg,
      dpop: login.dpop,
      data: TelegramLoginRequest(
        deviceId: login.deviceId,
        code: code,
        language: language == 'ru' ? 'ru' : 'en',
      ).toJson(),
    );
    return login.complete(response);
  }
}

class TelegramLoginFlowService {
  static Future<TelegramLoginResponse> sendCode({
    required String code,
    required String language,
  }) async {
    if (code.length != 4) {
      throw AppException(code: AppErrorCode.incorrectLengthCode);
    }
    if (!RegExp(r'^[0-9]{4}$').hasMatch(code)) {
      throw AppException(code: AppErrorCode.incorrectCodeFormat);
    }
    return TelegramLoginService.sendCode(code: code, language: language);
  }
}
