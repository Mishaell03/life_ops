import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/models/recovery_key.dart';
import 'package:frontend/core/api/models/success_response.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/features/login/services/login.dart';

// API сервис
class RecoveryKeyService {
  static Future<SuccessResponse> save({
    required RecoveryKeyPayload payload,
    required String token,
  }) async {
    final session = await LoginService.session();
    if (session.accessToken != token) {
      throw AppException(code: AppErrorCode.sessionTokenNotFound);
    }
    final response = await LoginService.request(
      url: ApiConfig.recoveryKey,
      session: session,
      dpop: DPoPService(scope: session.dpopScope),
      data: payload.toJson(),
    );

    return SuccessResponse.fromJson(response);
  }

  static Future<RecoveryKeyPayload> get({required String token}) async {
    final session = await LoginService.session();
    if (session.accessToken != token) {
      throw AppException(code: AppErrorCode.sessionTokenNotFound);
    }
    final response = await LoginService.request(
      url: ApiConfig.recoveryKey,
      session: session,
      dpop: DPoPService(scope: session.dpopScope),
      get: true,
    );

    return RecoveryKeyPayload.fromJson(response);
  }
}

// Бизнес логика
class RecoveryKeyFlowService {
  static bool _passwordValidate(String password) {
    return RegExp(r'[a-zа-я]').hasMatch(password) &&
        RegExp(r'[A-ZА-Я]').hasMatch(password) &&
        RegExp(r'[\d]').hasMatch(password) &&
        RegExp(r'[^\p{L}\d\s]', unicode: true).hasMatch(password);
  }

  static Future<void> createRecoveryKey({required String password}) async {
    final session = await LoginService.session();

    if (password.length < 8) {
      throw AppException(code: AppErrorCode.shortPassword);
    }

    if (!_passwordValidate(password)) {
      throw AppException(code: AppErrorCode.easyPassword);
    }

    final payload = await CryptoService.hasKey
        ? await CryptoService.createRecoveryKeyPayload(
            password: password, accountId: session.userId)
        : await CryptoService.register(
            password: password, accountId: session.userId);

    final response = await RecoveryKeyService.save(
      payload: payload,
      token: session.accessToken,
    );

    if (!response.success) {
      throw AppException(code: AppErrorCode.unknown);
    }
  }

  static Future<void> decryptRecoveryKey({
    required RecoveryKeyPayload payload,
    required String password,
  }) async {
    if (password.isEmpty) {
      throw AppException(code: AppErrorCode.emptyPassword);
    }

    final session = await LoginService.session();
    await CryptoService.restoreFromPassword(
      password: password,
      payload: payload,
      accountId: session.userId,
    );
  }

  static Future<RecoveryKeyPayload> loadRecoveryPayload() async {
    final session = await LoginService.session();
    return RecoveryKeyService.get(token: session.accessToken);
  }
}
