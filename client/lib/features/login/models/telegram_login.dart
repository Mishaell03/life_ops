import 'package:frontend/features/login/models/login.dart';

typedef TelegramLoginResponse = LoginResponse;

class TelegramLoginRequest {
  final String deviceId;
  final String code;
  final String language;

  const TelegramLoginRequest({
    required this.deviceId,
    required this.code,
    required this.language,
  });

  Map<String, dynamic> toJson() {
    return {
      'device_id': deviceId,
      'code': code,
      'language': language,
    };
  }
}
