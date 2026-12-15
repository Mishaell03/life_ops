import 'package:argon2/argon2.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:cryptography/cryptography.dart';
import 'package:frontend/core/api/models/recovery_key.dart';

import 'dart:math';
import 'dart:typed_data';
import 'dart:convert';

import 'package:frontend/core/security/key_pair.dart';
import 'package:frontend/core/errors/crypto.dart';
import 'key_lock.dart';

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

// крипто-крипто сервис
class CryptoService {
  static const _masterKeyStorageKey = 'master_key';
  static const _accountStorageKey = 'master_key_account_v1';

  // Once bound, legacy unscoped calls fail closed rather than mixing accounts.
  static Future<void> _checkAccount(String? accountId) async {
    final owner = await _storage.read(key: _accountStorageKey);
    if (owner != null && owner != accountId) {
      throw MasterKeyAccountException();
    }
    if (owner == null &&
        accountId != null &&
        await _storage.read(key: _masterKeyStorageKey) != null) {
      throw MasterKeyAccountException(requiresBinding: true);
    }
    if (accountId != null && accountId.isEmpty) {
      throw ArgumentError('Empty account ID');
    }
  }

  /// Explicitly associate an existing local key after authenticated ownership
  /// has been established by the caller. Never guesses ownership of legacy keys.
  static Future<void> bindToAccount({required String accountId}) =>
      KeyLock.run(() async {
        if (accountId.isEmpty) throw ArgumentError('Empty account ID');
        final owner = await _storage.read(key: _accountStorageKey);
        if (owner != null && owner != accountId) {
          throw StateError('Master key account mismatch');
        }
        await _getMasterKey();
        await _storage.write(key: _accountStorageKey, value: accountId);
      });

  /// === ПРИВАТНЫЕ МЕТОДЫ ===

  // хранилище
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(),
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
      return KeyPairService.decodeField(stored, 32);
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

  static Future<void> _importMasterKey(
    Uint8List masterKey, {
    String? accountId,
  }) async {
    try {
      if (masterKey.length != 32) {
        throw const CryptoException(CryptoErrorCode.invalidMasterKey);
      }
      final existing = await _storage.read(key: _masterKeyStorageKey);
      if (existing != null) {
        final bytes = KeyPairService.decodeField(existing, 32);
        var difference = 0;
        for (var i = 0; i < 32; i++) {
          difference |= bytes[i] ^ masterKey[i];
        }
        if (difference != 0) {
          throw const CryptoException(CryptoErrorCode.invalidMasterKey);
        }
        return;
      }
      // Bind first: interrupted writes fail closed, never leave an unbound key.
      if (accountId != null) {
        await _storage.write(key: _accountStorageKey, value: accountId);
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
  /// Explicit authentication boundary reset; DPoP and X25519 are unaffected.
  static Future<void> resetForAuthentication() => KeyLock.run(() async {
    await _storage.delete(key: _masterKeyStorageKey);
    await _storage.delete(key: _accountStorageKey);
  });

  static Future<void> clearKey({String? accountId}) => KeyLock.run(() async {
    await _checkAccount(accountId);
    try {
      await _storage.delete(key: _masterKeyStorageKey);
      await _storage.delete(key: _accountStorageKey);
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  });

  // создание ключа
  static Future<RecoveryKeyPayload> register({
    required String password,
    String? accountId,
  }) => KeyLock.run(() async {
    await _checkAccount(accountId);
    try {
      if (await _storage.read(key: _masterKeyStorageKey) != null) {
        throw const CryptoException(CryptoErrorCode.invalidMasterKey);
      }
      final masterKey = _randomBytes(32);
      final payload = await _wrapMasterKeyWithPassword(masterKey, password);
      await _importMasterKey(masterKey, accountId: accountId);
      return payload;
    } on CryptoException {
      rethrow;
    } catch (e, st) {
      throw CryptoException(
        CryptoErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  });

  // смена пароля
  static Future<RecoveryKeyPayload> createRecoveryKeyPayload({
    required String password,
    String? accountId,
  }) => KeyLock.run(() async {
    await _checkAccount(accountId);
    final masterKey = await _getMasterKey();

    return _wrapMasterKeyWithPassword(masterKey, password);
  });

  // востановление через пароль
  static Future<void> restoreFromPassword({
    required String password,
    required RecoveryKeyPayload payload,
    String? accountId,
  }) => KeyLock.run(() async {
    await _checkAccount(accountId);
    try {
      final salt = KeyPairService.decodeField(payload.salt, 16);
      final encryptedMasterKey = KeyPairService.decodeField(
        payload.encryptedMasterKey,
        32,
      );
      final nonce = KeyPairService.decodeField(payload.nonce, 12);
      final tag = KeyPairService.decodeField(payload.tag, 16);
      final wrappingKey = _deriveWrappingKey(password, salt);
      final masterKey = await _decrypt(
        cipherText: encryptedMasterKey,
        nonce: nonce,
        tag: tag,
        keyBytes: wrappingKey,
      );
      await _importMasterKey(masterKey, accountId: accountId);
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
  });

  /// Accepts only an authenticated v1 QR envelope, not arbitrary plaintext keys.
  static Future<void> importMasterKeyFromDevice({
    required EcdhEncryptResult envelope,
    required String accountId,
    bool resetExisting = false,
  }) => KeyLock.run(() async {
    if (!resetExisting) await _checkAccount(accountId);
    if (accountId.isEmpty) throw ArgumentError('Empty account ID');
    if (envelope.cryptoVersion != 'ecdh-x25519-hkdf-aes-gcm-v1') {
      throw const CryptoException(CryptoErrorCode.invalidRecoveryPayload);
    }
    final masterKey = await KeyPairService.decryptForSender(
      ciphertextB64: envelope.ciphertextB64,
      nonceB64: envelope.nonceB64,
      tagB64: envelope.tagB64,
      senderPubKeyB64: envelope.senderPubKeyB64,
    );
    // Validate the authenticated transfer before deleting any old local key.
    if (masterKey.length != 32) {
      throw const CryptoException(CryptoErrorCode.invalidMasterKey);
    }
    if (resetExisting) await resetForAuthentication();
    await _importMasterKey(masterKey, accountId: accountId);
  });

  // шифрование ключа доступа публичным ключом другого устройства
  static Future<EcdhEncryptResult> exportMasterKeyForDevice({
    required String recipientPubKeyB64,
    String? accountId,
  }) => KeyLock.run(() async {
    await _checkAccount(accountId);
    final masterKey = await _getMasterKey();

    return KeyPairService.encryptForRecipient(
      data: masterKey,
      recipientPubKeyB64: recipientPubKeyB64,
    );
  });
}
