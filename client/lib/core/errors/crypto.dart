import 'package:flutter/cupertino.dart';
import 'package:frontend/l10n/app_localizations.dart';

enum CryptoErrorCode {
  masterKeyNotFound,
  invalidMasterKey,
  invalidRecoveryPayload,
  encryptionFailed,
  decryptionFailed,
  storageError,
  unknown,
}

/// No account identifiers or key material are included in this error.
class MasterKeyAccountException extends StateError {
  final bool requiresBinding;

  MasterKeyAccountException({this.requiresBinding = false})
    : super(requiresBinding
          ? 'Legacy master key requires explicit account binding'
          : 'Master key belongs to a different account context');
}

class CryptoException implements Exception {
  final CryptoErrorCode code;
  final Object? originalError;
  final StackTrace? stackTrace;

  const CryptoException(this.code, {this.originalError, this.stackTrace});

  @override
  String toString() {
    return 'CryptoException(code: $code)';
  }
}

extension CryptoExceptionLocalization on CryptoException {
  String localizedMessage(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    switch (code) {
      case CryptoErrorCode.masterKeyNotFound:
        return t.errorCryptoMasterKeyNotFound;
      case CryptoErrorCode.invalidMasterKey:
        return t.errorCryptoInvalidMasterKey;
      case CryptoErrorCode.invalidRecoveryPayload:
        return t.errorCryptoInvalidRecoveryPayload;
      case CryptoErrorCode.encryptionFailed:
        return t.errorEncryptionFailed;
      case CryptoErrorCode.decryptionFailed:
        return t.errorDecryptionFailed;
      case CryptoErrorCode.storageError:
        return t.errorSecurityStorage;
      case CryptoErrorCode.unknown:
        return t.errorSomethingIsWrong;
    }
  }
}
