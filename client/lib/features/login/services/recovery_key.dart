import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/models/recovery_key.dart';
import 'package:frontend/core/api/models/success_response.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/errors/crypto.dart';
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
    if (password.length < 8) {
      throw AppException(code: AppErrorCode.shortPassword);
    }

    if (!_passwordValidate(password)) {
      throw AppException(code: AppErrorCode.easyPassword);
    }

    var stage = 'RECOVERY_SESSION_INVALID';
    try {
      final session = await LoginService.session();
      stage = 'RECOVERY_KEY_PREPARATION_FAILED';
      final payload = await CryptoService.hasKey
          ? await CryptoService.createRecoveryKeyPayload(
              password: password, accountId: session.userId)
          : await CryptoService.register(
              password: password, accountId: session.userId);

      stage = 'RECOVERY_SAVE_FAILED';
      final response = await RecoveryKeyService.save(
        payload: payload,
        token: session.accessToken,
      );
      if (!response.success) {
        throw ApiException(message: 'Recovery key was not saved.', backendCode: stage);
      }
    } on MasterKeyAccountException catch (e) {
      throw ApiException(
        message: 'The existing encryption key requires confirmed account ownership. It was not replaced.',
        backendCode: e.requiresBinding
            ? 'RECOVERY_KEY_ACCOUNT_UNBOUND'
            : 'RECOVERY_KEY_ACCOUNT_MISMATCH',
      );
    } on CryptoException {
      rethrow;
    } on ApiException catch (e) {
      throw ApiException(
        message: e.message,
        backendCode: e.backendCode ?? stage,
        statusCode: e.statusCode,
      );
    } catch (_) {
      throw ApiException(
        message: 'Recovery setup could not be completed. Existing keys were preserved.',
        backendCode: stage,
      );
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
