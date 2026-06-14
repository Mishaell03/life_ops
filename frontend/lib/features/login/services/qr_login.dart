import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/requests/post.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/features/login/models/qr_login.dart';

class QrLoginService {
  static Future<QrLoginResponse> createCode({required String language}) async {
    final deviceId = await DeviceIdService.deviceId();
    final publicKey = await KeyPairService.getOrGenerate();

    final request = QrLoginRequest(
      deviceId: deviceId,
      publicKey: publicKey,
      language: language,
    );

    final response = await PostJsonService.request(
      url: ApiConfig.loginQr,
      data: request.toJson(),
    );

    return QrLoginResponse.fromJson(response);
  }
}
