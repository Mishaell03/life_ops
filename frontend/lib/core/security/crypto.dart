import 'package:argon2/argon2.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:cryptography/cryptography.dart';

import 'dart:math';
import 'dart:typed_data';
import 'dart:convert';

import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/core/errors/crypto.dart';

// отправка на сервак
class RecoveryKeyPayload {
  final String salt;
  final String encryptedMasterKey;
  final String nonce;
  final String tag;

  const RecoveryKeyPayload({
    required this.salt,
    required this.encryptedMasterKey,
    required this.nonce,
    required this.tag,
  });

  Map<String, dynamic> toJson() => {
    'salt': salt,
    'encrypted_master_key': encryptedMasterKey,
    'nonce': nonce,
    'tag': tag,
  };
}

// внутренний результат шифрования
class _EncryptResult {
  final Uint8List ciphertext;
  final Uint8List nonce;
  final Uint8List tag;

  const _EncryptResult({
    required this.ciphertext,
    required this.nonce,
    required this.tag,
  });
}

// QR code
class EphemeralKeyPairData {
  final SimpleKeyPair keyPair;
  final String pubKeyB64;

  const EphemeralKeyPairData({required this.keyPair, required this.pubKeyB64});
}

// крипто-крипто сервис
class CryptoService {
  static const _masterKeyStorageKey = 'master_key';

  /// === ПРИВАТНЫЕ МЕТОДЫ ===

  // хранилище
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(encryptedSharedPreferences: true),
    iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock),
    mOptions: MacOsOptions(accessibility: KeychainAccessibility.first_unlock),
    webOptions: WebOptions(),
    wOptions: WindowsOptions(),
    lOptions: LinuxOptions(),
  );

  // генератор случайных данных
  static Uint8List _randomBytes(int count) {
    final rng = Random.secure();
    return Uint8List.fromList(List.generate(count, (_) => rng.nextInt(256)));
  }

  // ключ шифрования из пароля
  static Uint8List _deriveWrappingKey(String password, Uint8List salt) {
    final generator = Argon2BytesGenerator();

    generator.init(
      Argon2Parameters(
        Argon2Parameters.ARGON2_id,
        salt,
        version: Argon2Parameters.ARGON2_VERSION_13,
        iterations: 5,
        memoryPowerOf2: 16,
        lanes: 2,
      ),
    );

    final wrappingKey = Uint8List(32);
    generator.generateBytes(utf8.encode(password), wrappingKey);
    return wrappingKey;
  }

  // шифрование данных
  static Future<_EncryptResult> _encrypt(
    Uint8List plaintext,
    Uint8List keyBytes,
  ) async {
    try {
      final algorithm = AesGcm.with256bits();
      final key = await algorithm.newSecretKeyFromBytes(keyBytes);
      final nonce = _randomBytes(12);

      final box = await algorithm.encrypt(
        plaintext,
        secretKey: key,
        nonce: nonce,
      );

      return _EncryptResult(
        ciphertext: Uint8List.fromList(box.cipherText),
        nonce: Uint8List.fromList(nonce),
        tag: Uint8List.fromList(box.mac.bytes),
      );
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.encryptionFailed,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // распаковка данных
  static Future<Uint8List> _decrypt({
    required Uint8List cipherText,
    required Uint8List nonce,
    required Uint8List tag,
    required Uint8List keyBytes,
  }) async {
    try {
      final algorithm = AesGcm.with256bits();
      final key = await algorithm.newSecretKeyFromBytes(keyBytes);

      final box = SecretBox(cipherText, nonce: nonce, mac: Mac(tag));

      final plaintext = await algorithm.decrypt(box, secretKey: key);
      return Uint8List.fromList(plaintext);
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.decryptionFailed,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // получение ключа
  static Future<Uint8List> _getMasterKey() async {
    try {
      final stored = await _storage.read(key: _masterKeyStorageKey);

      if (stored == null) {
        throw const CryptoException(CryptoErrorCode.masterKeyNotFound);
      }
      return Uint8List.fromList(base64Decode(stored));
    } on CryptoException {
      rethrow;
    } on FormatException catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.invalidMasterKey,
        originalError: e,
        stackTrace: st,
      );
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // упаковка секрета с паролем
  static Future<RecoveryKeyPayload> _wrapMasterKeyWithPassword(
    Uint8List masterKey,
    String password,
  ) async {
    final salt = _randomBytes(16);
    final wrappingKey = _deriveWrappingKey(password, salt);
    final encrypted = await _encrypt(masterKey, wrappingKey);

    return RecoveryKeyPayload(
      salt: base64Encode(salt),
      encryptedMasterKey: base64Encode(encrypted.ciphertext),
      nonce: base64Encode(encrypted.nonce),
      tag: base64Encode(encrypted.tag),
    );
  }

  static Future<void> _importMasterKey(Uint8List masterKey) async {
    try {
      if (masterKey.length != 32) {
        throw const CryptoException(CryptoErrorCode.invalidMasterKey);
      }
      await _storage.write(
        key: _masterKeyStorageKey,
        value: base64Encode(masterKey),
      );
    } on CryptoException {
      rethrow;
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  /// === ПУБЛИЧНЫЕ МЕТОДЫ ===
  // проверка на наличие ключа шифрования
  static Future<bool> get hasKey async {
    try {
      final stored = await _storage.read(key: _masterKeyStorageKey);
      return stored != null;
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // удалить мастер ключ
  static Future<void> clearKey() async {
    try {
      await _storage.delete(key: _masterKeyStorageKey);
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // создание токена
  static Future<RecoveryKeyPayload?> register({String? password}) async {
    try {
      final masterKey = _randomBytes(32);

      await _storage.write(
        key: _masterKeyStorageKey,
        value: base64Encode(masterKey),
      );

      if (password == null) return null;

      return _wrapMasterKeyWithPassword(masterKey, password);
    } on CryptoException {
      rethrow;
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // смена пароля
  static Future<RecoveryKeyPayload> createRecoveryKeyPayload({
    required String password,
  }) async {
    final masterKey = await _getMasterKey();

    return _wrapMasterKeyWithPassword(masterKey, password);
  }

  // востановление через пароль
  static Future<void> restoreFromPassword({
    required String password,
    required RecoveryKeyPayload payload,
  }) async {
    try {
      final salt = Uint8List.fromList(base64Decode(payload.salt));
      final encryptedMasterKey = Uint8List.fromList(
        base64Decode(payload.encryptedMasterKey),
      );
      final nonce = Uint8List.fromList(base64Decode(payload.nonce));
      final tag = Uint8List.fromList(base64Decode(payload.tag));
      final wrappingKey = _deriveWrappingKey(password, salt);
      final masterKey = await _decrypt(
        cipherText: encryptedMasterKey,
        nonce: nonce,
        tag: tag,
        keyBytes: wrappingKey,
      );
      await _importMasterKey(masterKey);
    } on FormatException catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.invalidRecoveryPayload,
        originalError: e,
        stackTrace: st,
      );
    } on CryptoException {
      rethrow;
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.decryptionFailed,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // шифрование ключа доступа публичным ключом другого устройства
  static Future<EcdhEncryptResult> exportMasterKeyForDevice({
    required String recipientPubKeyB64,
  }) async {
    final masterKey = await _getMasterKey();

    return KeyPairService.encryptForRecipient(
      data: masterKey,
      recipientPubKeyB64: recipientPubKeyB64,
    );
  }
}
