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

  const CryptoException(
      this.code, {
        this.originalError,
        this.stackTrace,
      });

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
        return t.cryptoMasterKeyNotFound;
      case CryptoErrorCode.invalidMasterKey:
        return t.cryptoInvalidMasterKey;
      case CryptoErrorCode.invalidRecoveryPayload:
        return t.cryptoInvalidRecoveryPayload;
      case CryptoErrorCode.encryptionFailed:
        return t.cryptoEncryptionFailed;
      case CryptoErrorCode.decryptionFailed:
        return t.cryptoDecryptionFailed;
      case CryptoErrorCode.storageError:
        return t.cryptoStorageError;
      case CryptoErrorCode.unknown:
        return t.cryptoUnknownError;
    }
  }
}