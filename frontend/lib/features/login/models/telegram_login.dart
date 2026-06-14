class TelegramLoginResponse {
  final String session;
  final bool hasTrashedDevice;
  final bool isNewAccount;

  const TelegramLoginResponse({
    required this.session,
    required this.hasTrashedDevice,
    required this.isNewAccount
  });

  factory TelegramLoginResponse.fromJson(Map<String, dynamic> json) {
    return TelegramLoginResponse(
      session: json['session'] as String,
      hasTrashedDevice: json['has_trusted_devices'] as bool,
      isNewAccount: json['is_new_account'] as bool,
    );
  }
}

class TelegramLoginRequest {
  final String deviceId;
  final String code;
  final String publicKey;
  final String language;

  const TelegramLoginRequest({
    required this.deviceId,
    required this.code,
    required this.publicKey,
    required this.language,
  });

  Map<String, dynamic> toJson() {
    return {
      'device_id': deviceId,
      'code': code,
      'public_key': publicKey,
      'language': language,
    };
  }
}