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

class CryptoException implements Exception {
  final CryptoErrorCode code;
  final Object? originalError;
  final StackTrace? stackTrace;

  const CryptoException(this.code, {this.originalError, this.stackTrace});

  @override
  String toString() {
    return 'CryptoException(code: $code, originalError: $originalError)';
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
