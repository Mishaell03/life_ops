import 'package:flutter/cupertino.dart';
import 'package:frontend/l10n/app_localizations.dart';

enum KeyPairErrorCode {
  privateKeyNotFound,
  publicKeyInvalid,
  encryptedDataInvalid,
  encryptionFailed,
  decryptionFailed,
  storageError,
  unknown,
}

class KeyPairException implements Exception {
  final KeyPairErrorCode code;
  final Object? originalError;
  final StackTrace? stackTrace;

  const KeyPairException(this.code, {this.originalError, this.stackTrace});

  @override
  String toString() {
    return 'KeyPairException(code: $code, originalError: $originalError)';
  }
}

extension KeyPairExceptionLocalization on KeyPairException {
  String localizedMessage(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    switch (code) {
      case KeyPairErrorCode.privateKeyNotFound:
        return t.keyPairPrivateKeyNotFound;

      case KeyPairErrorCode.publicKeyInvalid:
        return t.keyPairPublicKeyInvalid;

      case KeyPairErrorCode.encryptedDataInvalid:
        return t.keyPairEncryptedDataInvalid;

      case KeyPairErrorCode.encryptionFailed:
        return t.keyPairEncryptionFailed;

      case KeyPairErrorCode.decryptionFailed:
        return t.keyPairDecryptionFailed;

      case KeyPairErrorCode.storageError:
        return t.keyPairStorageError;

      case KeyPairErrorCode.unknown:
        return t.keyPairUnknownError;
    }
  }
}