import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';
import 'package:cryptography/cryptography.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:frontend/core/errors/key_pair.dart';

// отправка на сервак
class EcdhEncryptResult {
  final String ciphertextB64;
  final String nonceB64;
  final String tagB64;
  final String senderPubKeyB64;

  const EcdhEncryptResult({
    required this.ciphertextB64,
    required this.nonceB64,
    required this.tagB64,
    required this.senderPubKeyB64,
  });

  Map<String, dynamic> toJson() => {
    'encrypted_master_key': ciphertextB64,
    'nonce': nonceB64,
    'tag': tagB64,
    'sender_public_key': senderPubKeyB64,
  };
}

class KeyPairService {
  static const _privateKeyStorageKey = 'user_private_key';
  static const _publicKeyStorageKey = 'user_public_key';

  /// === ПРИВАТНЫЕ ФУНКЦИИ ===
  // хранилище
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(encryptedSharedPreferences: true),
    iOptions: IOSOptions(accessibility: KeychainAccessibility.first_unlock),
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

    final tempKeyPair = SimpleKeyPairData(
      privateKeyBytes,
      publicKey: SimplePublicKey([], type: KeyPairType.x25519),
      type: KeyPairType.x25519,
    );
    final fullKeyPair = await algorithm.newKeyPairFromSeed(privateKeyBytes);
    return fullKeyPair.extractPublicKey();
  }

  /// === ПУБЛИЧНЫЕ ФУНКЦИИ ===
  // создание ключей
  static Future<String> generate() async {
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
  static Future<String> getPublicKey() async {
    try {
      final publicStored = await _storage.read(key: _publicKeyStorageKey);

      if (publicStored != null) {
        return publicStored;
      }

      final privateStored = await _storage.read(key: _privateKeyStorageKey);

      if (privateStored == null) {
        throw const KeyPairException(KeyPairErrorCode.privateKeyNotFound);
      }

      final derived = await _derivePublicKey(base64Decode(privateStored));

      final publicKeyBytes = Uint8List.fromList(derived.bytes);
      final publicKeyB64 = base64Encode(publicKeyBytes);

      await _storage.write(key: _publicKeyStorageKey, value: publicKeyB64);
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
  static Future<SimpleKeyPair> getPrivateKey() async {
    try {
      final privateStored = await _storage.read(key: _privateKeyStorageKey);
      final publicStored = await _storage.read(key: _publicKeyStorageKey);

      if (privateStored == null) {
        throw KeyPairException(KeyPairErrorCode.privateKeyNotFound);
      }

      Uint8List publicKeyBytes;
      if (publicStored != null) {
        publicKeyBytes = base64Decode(publicStored);
      } else {
        final derived = await _derivePublicKey(base64Decode(privateStored));
        publicKeyBytes = Uint8List.fromList(derived.bytes);

        await _storage.write(
          key: _publicKeyStorageKey,
          value: base64Encode(publicKeyBytes),
        );
      }

      return SimpleKeyPairData(
        base64Decode(privateStored),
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

  // шифрование побличным другого устройства
  static Future<EcdhEncryptResult> encryptForRecipient({
    required Uint8List data,
    required String recipientPubKeyB64,
  }) async {
    try {

      final algorithm = X25519();
      final ourPairKey = await getPrivateKey();

      final recipientPub = SimplePublicKey(
        base64Decode(recipientPubKeyB64),
        type: KeyPairType.x25519,
      );

      final sharedSecret = await algorithm.sharedSecretKey(
        keyPair: ourPairKey,
        remotePublicKey: recipientPub,
      );

      final sharedSecretBytes = Uint8List.fromList(
        await sharedSecret.extractBytes(),
      );

      final aes = AesGcm.with256bits();
      final aesKey = await aes.newSecretKeyFromBytes(sharedSecretBytes);
      final nonce = _randomBytes(12);

      final box = await aes.encrypt(data, secretKey: aesKey, nonce: nonce);

      final ourPubB64 = await getPublicKey();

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
        base64Decode(senderPubKeyB64),
        type: KeyPairType.x25519,
      );

      final sharedSecret = await algorithm.sharedSecretKey(
        keyPair: ourPairKey,
        remotePublicKey: senderPub,
      );

      final sharedSecretBytes = Uint8List.fromList(
        await sharedSecret.extractBytes(),
      );

      final aes = AesGcm.with256bits();
      final aesKey = await aes.newSecretKeyFromBytes(sharedSecretBytes);

      final box = SecretBox(
        base64Decode(ciphertextB64),
        nonce: base64Decode(nonceB64),
        mac: Mac(base64Decode(tagB64)),
      );

      final plaintext = await aes.decrypt(
        box,
        secretKey: aesKey,
      );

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
  static Future<void> clearKeyPair() async {
    await _storage.delete(key: _privateKeyStorageKey);
    await _storage.delete(key: _publicKeyStorageKey);
  }
}
