import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/requests/post.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/features/login/models/telegram_login.dart';

class TelegramLoginService {
  static Future<TelegramLoginResponse> sendCode({
    required String code,
    required String language
}) async {
    final deviceId = await DeviceIdService.deviceId();
    final publicKey = await KeyPairService.getOrGenerate();

    final data = {
      'device_id': deviceId,
      'code': code.trim(),
      'public_key': publicKey,
      'language': language
    };

    final response = await PostJsonService.request(
        url: ApiConfig.loginTg,
        data: data
    );

    return TelegramLoginResponse.fromJson(response);
  }
}