import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/requests/post.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/core/security/session.dart';
import 'package:frontend/features/login/models/telegram_login.dart';

class TelegramLoginService {
  static Future<TelegramLoginResponse> sendCode({
    required String code,
    required String language,
  }) async {
    final deviceId = await DeviceIdService.deviceId();
    final publicKey = await KeyPairService.getOrGenerate();

    final request = TelegramLoginRequest(
      deviceId: deviceId,
      code: code.trim(),
      publicKey: publicKey,
      language: language,
    );

    final response = await PostJsonService.request(
      url: ApiConfig.loginTg,
      data: request.toJson(),
    );

    return TelegramLoginResponse.fromJson(response);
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

    if (!RegExp(r'^[0-9]+$').hasMatch(code)) {
      throw AppException(code: AppErrorCode.incorrectCodeFormat);
    }

    final response = await TelegramLoginService.sendCode(
      code: code,
      language: language,
    );

    await SessionService.save(response.session);

    return TelegramLoginResponse(
      session: response.session,
      hasTrashedDevice: response.hasTrashedDevice,
      isNewAccount: response.isNewAccount,
    );
  }
}
