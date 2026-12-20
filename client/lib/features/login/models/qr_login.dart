class QrLoginResponse {
  final String code;
  final int expiresIn;

  const QrLoginResponse({required this.code, required this.expiresIn});

  factory QrLoginResponse.fromJson(Map<String, dynamic> json) {
    return QrLoginResponse(
      code: json['code'] as String,
      expiresIn: json['expires_in'] as int,
    );
  }
}

class QrLoginRequest {
  final String deviceId;
  final String publicKey;
  final String language;

  const QrLoginRequest({
    required this.deviceId,
    required this.publicKey,
    required this.language,
  });

  Map<String, dynamic> toJson() {
    return {
      'device_id': deviceId,
      'public_key': publicKey,
      'language': language,
    };
  }
}
