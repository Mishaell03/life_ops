import 'package:flutter/cupertino.dart';
import 'package:frontend/l10n/app_localizations.dart';

enum AppErrorCode {
  networkError,
  timeout,
  unauthorized,
  notFound,
  validationError,
  serverError,
  invalidResponse,
  sessionTokenNotFound,
  shortPassword,
  easyPassword,
  emptyPassword,
  incorrectLengthCode,
  incorrectCodeFormat,
  unknown,
}

class AppException implements Exception {
  final AppErrorCode code;

  AppException({required this.code});

  @override
  String toString() => code.toString();
}

extension AppErrorCodeX on AppErrorCode {
  String localizedMessage(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    switch (this) {
      case AppErrorCode.networkError:
        return t.errorNetwork;
      case AppErrorCode.timeout:
        return t.errorTimeout;
      case AppErrorCode.unauthorized:
        return t.errorUnauthorized;
      case AppErrorCode.notFound:
        return t.errorNotFound;
      case AppErrorCode.validationError:
        return t.errorValidation;
      case AppErrorCode.serverError:
        return t.errorServer;
      case AppErrorCode.invalidResponse:
        return t.errorInvalidResponse;

      case AppErrorCode.shortPassword:
        return t.errorPasswordTooShort;
      case AppErrorCode.easyPassword:
        return t.errorPasswordTooEasy;
      case AppErrorCode.sessionTokenNotFound:
        return t.errorSessionTokenNotFound;
      case AppErrorCode.emptyPassword:
        return t.errorEmptyPassword;

      case AppErrorCode.incorrectLengthCode:
        return t.errorIncorrectCodeLength;
      case AppErrorCode.incorrectCodeFormat:
        return t.errorIncorrectCodeFormat;

      default:
        return t.errorSomethingIsWrong;
    }
  }
}
