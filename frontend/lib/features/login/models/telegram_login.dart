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