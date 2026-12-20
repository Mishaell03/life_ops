import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/models/recovery_key.dart';
import 'package:frontend/core/api/models/success_response.dart';
import 'package:frontend/core/api/requests/get.dart';
import 'package:frontend/core/api/requests/post.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/security/session.dart';

// API сервис
class RecoveryKeyService {
  static Future<SuccessResponse> save({
    required RecoveryKeyPayload payload,
    required String token,
  }) async {
    final response = await PostJsonService.request(
      url: ApiConfig.recoveryKey,
      token: token,
      data: payload.toJson(),
    );

    return SuccessResponse.fromJson(response);
  }

  static Future<RecoveryKeyPayload> get({required String token}) async {
    final response = await GetService.request(
        token: token, url: ApiConfig.recoveryKey);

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
    if (await CryptoService.hasKey) {
      await CryptoService.clearKey();
    }

    final sessionToken = await SessionService.read();

    if (sessionToken == null) {
      throw AppException(code: AppErrorCode.sessionTokenNotFound);
    }

    if (password.length < 8) {
      throw AppException(code: AppErrorCode.shortPassword);
    }

    if (!_passwordValidate(password)) {
      throw AppException(code: AppErrorCode.easyPassword);
    }

    final payload = await CryptoService.register(password: password);

    final response = await RecoveryKeyService.save(
      payload: payload,
      token: sessionToken.toString(),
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

    await CryptoService.restoreFromPassword(
      password: password,
      payload: payload,
    );
  }

  static Future<RecoveryKeyPayload> loadRecoveryPayload() async {
    final token = await SessionService.read();

    if (token == null) {
      throw AppException(code: AppErrorCode.sessionTokenNotFound);
    }

    return RecoveryKeyService.get(token: token);
  }
}
