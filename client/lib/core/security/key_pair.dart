import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';
import 'package:cryptography/cryptography.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:frontend/core/errors/key_pair.dart';
import 'key_lock.dart';

// отправка на сервак
class EcdhEncryptResult {
  final String cryptoVersion;
  final String ciphertextB64;
  final String nonceB64;
  final String tagB64;
  final String senderPubKeyB64;

  const EcdhEncryptResult({
    this.cryptoVersion = 'ecdh-x25519-hkdf-aes-gcm-v1',
    required this.ciphertextB64,
    required this.nonceB64,
    required this.tagB64,
    required this.senderPubKeyB64,
  });

  factory EcdhEncryptResult.fromJson(Map<String, dynamic> json) =>
      EcdhEncryptResult(
        cryptoVersion: json['crypto_version'] as String,
        ciphertextB64: json['encrypted_master_key'] as String,
        nonceB64: json['nonce'] as String,
        tagB64: json['tag'] as String,
        senderPubKeyB64: json['sender_public_key'] as String,
      );

  Map<String, dynamic> toJson() => {
    'crypto_version': cryptoVersion,
    'encrypted_master_key': ciphertextB64,
    'nonce': nonceB64,
    'tag': tagB64,
    'sender_public_key': senderPubKeyB64,
  };
}

class KeyPairService {
  static const _privateKeyStorageKey = 'user_private_key';
  static const _publicKeyStorageKey = 'user_public_key';
  static const _kdfInfo = 'lifeops-ecdh-aes-gcm-v1';

  /// === ПРИВАТНЫЕ ФУНКЦИИ ===
  // хранилище
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(),
    iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock),
    mOptions: MacOsOptions(accessibility: KeychainAccessibility.first_unlock),
    lOptions: LinuxOptions(),
    wOptions: WindowsOptions(),
    webOptions: WebOptions(),
  );

  // рандом
  static Uint8List _randomBytes(int count) {
    final rng = Random.secure();
    return Uint8List.fromList(List.generate(count, (_) => rng.nextInt(256)));
  }

  // публичный ключ из приватного
  static Future<SimplePublicKey> _derivePublicKey(
    Uint8List privateKeyBytes,
  ) async {
    final algorithm = X25519();
    final fullKeyPair = await algorithm.newKeyPairFromSeed(privateKeyBytes);
    return fullKeyPair.extractPublicKey();
  }

  /// === ПУБЛИЧНЫЕ ФУНКЦИИ ===
  // получить если есть или создать новый ключ
  static Future<String> getOrGenerate() => KeyLock.run(_getOrGenerate);

  static Future<String> _getOrGenerate() async {
    final privateStored = await _storage.read(key: _privateKeyStorageKey);

    if (privateStored == null) {
      if (await _storage.read(key: _publicKeyStorageKey) != null) {
        throw StateError('Incomplete X25519 key pair; refusing rotation');
      }
      return _generate();
    }

    return getPublicKey();
  }

  // создание ключей
  static Future<String> generate() => getOrGenerate();

  static Future<String> _generate() async {
    final algorithm = X25519();
    final keyPair = await algorithm.newKeyPair();

    final privateKey = await keyPair.extractPrivateKeyBytes();
    await _storage.write(
      key: _privateKeyStorageKey,
      value: base64Encode(privateKey),
    );

    final publicKey = await keyPair.extractPublicKey();
    final publicKeyB64 = base64Encode(publicKey.bytes);
    await _storage.write(key: _publicKeyStorageKey, value: publicKeyB64);

    return publicKeyB64;
  }

  // получение публичного ключа
  static Future<String> getPublicKey() => KeyLock.run(_getPublicKey);

  static Future<String> _getPublicKey() async {
    try {
      final publicStored = await _storage.read(key: _publicKeyStorageKey);

      final privateStored = await _storage.read(key: _privateKeyStorageKey);

      if (privateStored == null) {
        throw const KeyPairException(KeyPairErrorCode.privateKeyNotFound);
      }

      final privateBytes = decodeField(privateStored, 32);
      final derived = await _derivePublicKey(privateBytes);

      final publicKeyBytes = Uint8List.fromList(derived.bytes);
      final publicKeyB64 = base64Encode(publicKeyBytes);

      if (publicStored != null && publicStored != publicKeyB64) {
        throw StateError('Stored X25519 public/private key mismatch');
      }

      if (publicStored == null) {
        await _storage.write(key: _publicKeyStorageKey, value: publicKeyB64);
      }
      return publicKeyB64;
    } on KeyPairException {
      rethrow;
    } catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // получение приватного ключа
  /// Legacy local-only API. Never serialize or log the returned private key.
  static Future<SimpleKeyPair> getPrivateKey() => KeyLock.run(_getPrivateKey);

  static Future<SimpleKeyPair> _getPrivateKey() async {
    try {
      final privateStored = await _storage.read(key: _privateKeyStorageKey);
      final publicStored = await _storage.read(key: _publicKeyStorageKey);

      if (privateStored == null) {
        throw KeyPairException(KeyPairErrorCode.privateKeyNotFound);
      }

      final privateBytes = decodeField(privateStored, 32);
      final derived = await _derivePublicKey(privateBytes);
      final publicKeyBytes = Uint8List.fromList(derived.bytes);
      if (publicStored != null) {
        if (publicStored != base64Encode(publicKeyBytes)) {
          throw StateError('Stored X25519 public/private key mismatch');
        }
      } else {
        await _storage.write(
          key: _publicKeyStorageKey,
          value: base64Encode(publicKeyBytes),
        );
      }

      return SimpleKeyPairData(
        privateBytes,
        publicKey: SimplePublicKey(publicKeyBytes, type: KeyPairType.x25519),
        type: KeyPairType.x25519,
      );
    } on KeyPairException {
      rethrow;
    } catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.storageError,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // шифрование публичным ключом другого устройства
  static Future<EcdhEncryptResult> encryptForRecipient({
    required Uint8List data,
    required String recipientPubKeyB64,
  }) async {
    try {
      if (data.length != 32) {
        throw const FormatException('Expected a 32-byte master key');
      }
      final algorithm = X25519();
      final ourPairKey = await getPrivateKey();

      final recipientPub = SimplePublicKey(
        _decodePublicKey(recipientPubKeyB64),
        type: KeyPairType.x25519,
      );

      // создаём общий секрет:
      final sharedSecret = await algorithm.sharedSecretKey(
        keyPair: ourPairKey,
        remotePublicKey: recipientPub,
      );
      await _checkSharedSecret(sharedSecret);

      final nonce = _randomBytes(12);

      final hkdf = Hkdf(hmac: Hmac.sha256(), outputLength: 32);

      final aesKey = await hkdf.deriveKey(
        secretKey: sharedSecret,
        nonce: nonce,
        info: utf8.encode(_kdfInfo),
      );

      final aes = AesGcm.with256bits();

      // Шифруем данные.
      final box = await aes.encrypt(data, secretKey: aesKey, nonce: nonce);

      final ourPubB64 = base64Encode(
        (await ourPairKey.extractPublicKey()).bytes,
      );

      return EcdhEncryptResult(
        ciphertextB64: base64Encode(box.cipherText),
        nonceB64: base64Encode(nonce),
        tagB64: base64Encode(box.mac.bytes),
        senderPubKeyB64: ourPubB64,
      );
    } on FormatException catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.publicKeyInvalid,
        originalError: e,
        stackTrace: st,
      );
    } on KeyPairException {
      rethrow;
    } catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.encryptionFailed,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // расшифровка приватным ключом
  static Future<Uint8List> decryptForSender({
    required String ciphertextB64,
    required String nonceB64,
    required String tagB64,
    required String senderPubKeyB64,
  }) async {
    try {
      final algorithm = X25519();
      final ourPairKey = await getPrivateKey();

      final senderPub = SimplePublicKey(
        _decodePublicKey(senderPubKeyB64),
        type: KeyPairType.x25519,
      );

      final sharedSecret = await algorithm.sharedSecretKey(
        keyPair: ourPairKey,
        remotePublicKey: senderPub,
      );
      await _checkSharedSecret(sharedSecret);

      final nonce = decodeField(nonceB64, 12);

      final hkdf = Hkdf(hmac: Hmac.sha256(), outputLength: 32);

      final aesKey = await hkdf.deriveKey(
        secretKey: sharedSecret,
        nonce: nonce,
        info: utf8.encode(_kdfInfo),
      );

      final aes = AesGcm.with256bits();

      final box = SecretBox(
        decodeField(ciphertextB64, 32),
        nonce: nonce,
        mac: Mac(decodeField(tagB64, 16)),
      );

      // Расшифровываем.
      final plaintext = await aes.decrypt(box, secretKey: aesKey);

      if (plaintext.length != 32) {
        throw const FormatException('Invalid master key length');
      }
      return Uint8List.fromList(plaintext);
    } on FormatException catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.encryptedDataInvalid,
        originalError: e,
        stackTrace: st,
      );
    } on SecretBoxAuthenticationError catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.decryptionFailed,
        originalError: e,
        stackTrace: st,
      );
    } on KeyPairException {
      rethrow;
    } catch (e, st) {
      throw KeyPairException(
        KeyPairErrorCode.decryptionFailed,
        originalError: e,
        stackTrace: st,
      );
    }
  }

  // проврка на наличие ключей
  static Future<bool> get hasKeyPair async {
    final privateStored = await _storage.read(key: _privateKeyStorageKey);
    final publicStored = await _storage.read(key: _publicKeyStorageKey);
    return privateStored != null && publicStored != null;
  }

  // удаление ключей
  static Future<void> clearKeyPair() => KeyLock.run(() async {
    await _storage.delete(key: _privateKeyStorageKey);
    await _storage.delete(key: _publicKeyStorageKey);
  });

  static Uint8List decodeField(String value, int length) {
    final bytes = base64Decode(value);
    if (bytes.length != length || base64Encode(bytes) != value) {
      throw const FormatException('Invalid canonical Base64 field');
    }
    return bytes;
  }

  /// Validate a scanned/received key before showing a transfer confirmation.
  static void validatePublicKey(String value) => _decodePublicKey(value);

  static Uint8List _decodePublicKey(String value) {
    final bytes = decodeField(value, 32);
    final u = BigInt.parse(
      bytes.reversed.map((v) => v.toRadixString(16).padLeft(2, '0')).join(),
      radix: 16,
    );
    final p = (BigInt.one << 255) - BigInt.from(19);
    final hex = bytes.map((v) => v.toRadixString(16).padLeft(2, '0')).join();
    if (u <= BigInt.one ||
        u >= p - BigInt.one ||
        hex ==
            'e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800' ||
        hex ==
            '5f9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f1157') {
      throw const FormatException('Invalid X25519 public key');
    }
    return bytes;
  }

  static Future<void> _checkSharedSecret(SecretKey secret) async {
    if ((await secret.extractBytes()).every((b) => b == 0)) {
      throw const FormatException('Non-contributory X25519 key');
    }
  }
}
