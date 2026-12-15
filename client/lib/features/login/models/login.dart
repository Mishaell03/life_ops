import 'package:frontend/core/api/models/recovery_key.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/features/login/models/qr_login.dart';

class LoginResponse {
  final QrSession session;
  final RecoveryKeyPayload? recoveryKey;

  const LoginResponse({required this.session, this.recoveryKey});

  bool get isNewAccount => recoveryKey == null;

  factory LoginResponse.fromJson(
    Map<String, dynamic> json, {
    required String dpopScope,
    required String authBase,
  }) {
    final value = json['recovery_key'];
    final recovery = value == null
        ? null
        : RecoveryKeyPayload.fromJson(value as Map<String, dynamic>);
    if (recovery != null) {
      KeyPairService.decodeField(recovery.salt, 16);
      KeyPairService.decodeField(recovery.encryptedMasterKey, 32);
      KeyPairService.decodeField(recovery.nonce, 12);
      KeyPairService.decodeField(recovery.tag, 16);
    }
    return LoginResponse(
      session: QrSession.fromAuthentication(
        {...json, 'recovery_key': null},
        dpopScope: dpopScope,
        authBase: authBase,
      ),
      recoveryKey: recovery,
    );
  }
}
