import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/login.dart';
import 'package:frontend/features/login/services/qr_session.dart';

class UserProfile {
  final String? name;
  final String? phone;
  final String? email;

  const UserProfile({this.name, this.phone, this.email});

  factory UserProfile.fromJson(Map<String, dynamic> json) => UserProfile(
    name: json['name'] as String?,
    phone: json['phone'] as String?,
    email: json['email'] as String?,
  );
}

class ProfileService {
  static Future<UserProfile> load() async {
    final session = await LoginService.session();
    final json = await LoginService.request(
      url: ApiConfig.profile,
      dpop: DPoPService(scope: session.dpopScope),
      session: session,
      get: true,
    );
    return UserProfile.fromJson(json);
  }

  static Future<void> logout() async {
    QrSession? session;
    try {
      session = await QrSessionStore.read();
    } on ApiException catch (e) {
      if (e.backendCode != 'QR_SESSION_INVALID') rethrow;
      await QrSessionStore.discardInvalid();
      return;
    }
    if (session == null) return;
    if (session.authBase != ApiConfig.qrAuthBase) {
      throw ApiException(message: 'Session belongs to another authentication service.');
    }
    try {
      await LoginService.request(
        url: ApiConfig.logout,
        dpop: DPoPService(scope: session.dpopScope),
        session: session,
        status: 204,
      );
    } on ApiException catch (e) {
      if (e.statusCode != 401) rethrow;
      // Rejected credentials no longer authorize this session either.
    }
    await QrSessionStore.discard(session.sessionId);
  }
}
