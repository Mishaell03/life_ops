import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:cryptography/cryptography.dart' as crypto;
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/core/api/models/recovery_key.dart';
import 'package:frontend/core/errors/crypto.dart';
import 'package:frontend/core/errors/key_pair.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/security/dpop.dart';
import 'package:frontend/core/security/key_pair.dart';
import 'package:pointycastle/export.dart';

const storage = FlutterSecureStorage();
const alice =
    '77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a';
const bob = '5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb';
Uint8List hex(String s) => Uint8List.fromList(
  List.generate(
    s.length ~/ 2,
    (i) => int.parse(s.substring(i * 2, i * 2 + 2), radix: 16),
  ),
);
BigInt integer(List<int> bytes) => BigInt.parse(
  bytes.map((v) => v.toRadixString(16).padLeft(2, '0')).join(),
  radix: 16,
);
String b64url(List<int> v) => base64UrlEncode(v).replaceAll('=', '');
Uint8List decodeUrl(String v) => base64Url.decode(base64Url.normalize(v));
Map<String, dynamic> segment(String proof, int i) =>
    jsonDecode(utf8.decode(decodeUrl(proof.split('.')[i])))
        as Map<String, dynamic>;
Map<String, dynamic> vector() =>
    jsonDecode(File('../back/tests/qr_transfer_vector.json').readAsStringSync())
        as Map<String, dynamic>;
Future<void> seed(String privateHex) async {
  FlutterSecureStorage.setMockInitialValues({
    'user_private_key': base64Encode(hex(privateHex)),
  });
  await KeyPairService.getPublicKey();
}

Future<Uint8List> decrypt(EcdhEncryptResult e) =>
    KeyPairService.decryptForSender(
      ciphertextB64: e.ciphertextB64,
      nonceB64: e.nonceB64,
      tagB64: e.tagB64,
      senderPubKeyB64: e.senderPubKeyB64,
    );

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  setUp(() => FlutterSecureStorage.setMockInitialValues({}));

  test('DPoP raw ES256 signature, RFC7638 thumbprint and claims', () async {
    final service = DPoPService(scope: 'session-one');
    await service.initialize();
    final jwk = await service.publicJwk;
    expect(jwk.keys, ['crv', 'kty', 'x', 'y']);
    expect(
      await service.thumbprint,
      b64url(
        SHA256Digest().process(
          Uint8List.fromList(utf8.encode(jsonEncode(jwk))),
        ),
      ),
    );
    final proof = await service.createProof(
      method: 'POST',
      uri: Uri.parse('https://api.example:8443/base/token?q=1#fragment'),
    );
    expect(segment(proof, 0), {'typ': 'dpop+jwt', 'alg': 'ES256', 'jwk': jwk});
    final payload = segment(proof, 1);
    expect(payload['htu'], 'https://api.example:8443/base/token');
    expect(payload['htm'], 'POST');
    expect(payload.containsKey('ath'), isFalse);
    expect(
      payload['iat'],
      closeTo(DateTime.now().millisecondsSinceEpoch ~/ 1000, 2),
    );
    expect(decodeUrl(payload['jti'] as String), hasLength(32));
    final parts = proof.split('.');
    expect(parts.every((p) => !p.contains('=')), isTrue);
    final signature = decodeUrl(parts[2]);
    expect(signature, hasLength(64));
    final curve = ECDomainParameters('secp256r1');
    final point = curve.curve.createPoint(
      integer(decodeUrl(jwk['x']!)),
      integer(decodeUrl(jwk['y']!)),
    );
    final verifier = ECDSASigner(SHA256Digest())
      ..init(false, PublicKeyParameter(ECPublicKey(point, curve)));
    final sig = ECSignature(
      integer(signature.sublist(0, 32)),
      integer(signature.sublist(32)),
    );
    expect(
      verifier.verifySignature(
        Uint8List.fromList(ascii.encode('${parts[0]}.${parts[1]}')),
        sig,
      ),
      isTrue,
    );
    expect(
      verifier.verifySignature(
        Uint8List.fromList(ascii.encode('${parts[0]}.${parts[1]}x')),
        sig,
      ),
      isFalse,
    );
    final resource = await service.createProof(
      method: 'GET',
      uri: Uri.parse('https://api.example/resource'),
      accessToken: 'test.access.token',
    );
    expect(
      segment(resource, 1)['ath'],
      b64url(
        SHA256Digest().process(
          Uint8List.fromList(ascii.encode('test.access.token')),
        ),
      ),
    );
    expect(segment(resource, 1)['jti'], isNot(payload['jti']));
    final ws = await service.createWebSocketProof(
      uri: Uri.parse('wss://api.example:8443/base/ws?x=y'),
    );
    expect(segment(ws, 1)['htu'], 'https://api.example:8443/base/ws');
    expect(segment(ws, 1)['htm'], 'GET');
    expect(
      DPoPService.targetUri(Uri.parse('https://api.example')),
      'https://api.example/',
    );
    expect(
      DPoPService.targetUri(
        Uri.parse('https://api.example/base/a%2Fb%20c?ignored'),
      ),
      'https://api.example/base/a%2Fb%20c',
    );
    expect(
      DPoPService.targetUri(Uri.parse('ws://api.example/ws'), webSocket: true),
      'http://api.example/ws',
    );
    expect(
      () => DPoPService.targetUri(Uri.parse('https://user@api.example/')),
      throwsArgumentError,
    );
  });

  test(
    'DPoP initialization is persistent, scoped and race-safe; corruption never rotates',
    () async {
      final services = List.generate(12, (_) => DPoPService(scope: 'same'));
      await expectLater(services.first.publicJwk, throwsStateError);
      await Future.wait(services.map((s) => s.initialize()));
      expect(
        (await Future.wait(services.map((s) => s.thumbprint))).toSet(),
        hasLength(1),
      );
      final first = await services.first.thumbprint;
      final other = DPoPService(scope: 'other');
      await other.initialize();
      expect(await other.thumbprint, isNot(first));
      final stored = await storage.readAll();
      final key = stored.keys.firstWhere((k) => k.startsWith('dpop_'));
      await storage.write(key: key, value: 'corrupt');
      await expectLater(services.first.initialize(), throwsA(anything));
      expect(await storage.read(key: key), 'corrupt');
    },
  );

  test('fixed P-256 scalar matches independent RFC7638 vector', () async {
    final service = DPoPService(scope: 'fixed');
    final slot =
        'dpop_p256_v1_${b64url(SHA256Digest().process(Uint8List.fromList(utf8.encode('fixed'))))}';
    await storage.write(key: slot, value: b64url([...List.filled(31, 0), 1]));
    expect(await service.publicJwk, {
      'crv': 'P-256',
      'kty': 'EC',
      'x': 'axfR8uEsQkf4vOblY6RA8ncDfYEt6zOg9KE5RdiYwpY',
      'y': 'T-NC4v4af5uO5-tKfA-eFivOM1drMV7Oy7ZAaDe_UfU',
    });
    expect(
      await service.thumbprint,
      'xx0BcA-wMohw8atYDJOe6peGModklG2wRHBlXHMvl0M',
    );
  });

  test('X25519 generation is idempotent and separate from DPoP', () async {
    final keys = await Future.wait(
      List.generate(12, (_) => KeyPairService.generate()),
    );
    expect(keys.toSet(), hasLength(1));
    final oldPrivate = await storage.read(key: 'user_private_key');
    final dpop = DPoPService(scope: 'account');
    await dpop.initialize();
    expect(await storage.read(key: 'user_private_key'), oldPrivate);
    await KeyPairService.clearKeyPair();
    expect(await dpop.publicJwk, isNotEmpty);
  });

  test('incomplete/corrupt/mismatched X25519 keys never regenerate', () async {
    FlutterSecureStorage.setMockInitialValues({
      'user_public_key': vector()['recipient_public_key'] as String,
    });
    await expectLater(KeyPairService.generate(), throwsStateError);
    await seed(bob);
    await storage.write(
      key: 'user_public_key',
      value: base64Encode(List.filled(32, 7)),
    );
    await expectLater(KeyPairService.getPrivateKey(), throwsA(anything));
    expect(await storage.read(key: 'user_private_key'), base64Encode(hex(bob)));
    await storage.write(key: 'user_private_key', value: 'bad');
    await expectLater(KeyPairService.generate(), throwsA(anything));
    expect(await storage.read(key: 'user_private_key'), 'bad');
  });

  test(
    'backend QR vector decrypts exactly; tamper/invalid points rejected',
    () async {
      await seed(bob);
      final e = EcdhEncryptResult.fromJson(
        vector()['device_transfer'] as Map<String, dynamic>,
      );
      expect(await decrypt(e), List.generate(32, (i) => i));
      final tag = base64Decode(e.tagB64)..[0] ^= 1;
      await expectLater(
        decrypt(
          EcdhEncryptResult(
            ciphertextB64: e.ciphertextB64,
            nonceB64: e.nonceB64,
            tagB64: base64Encode(tag),
            senderPubKeyB64: e.senderPubKeyB64,
          ),
        ),
        throwsA(anything),
      );
      for (final point in [
        List.filled(32, 0),
        [1, ...List.filled(31, 0)],
        hex('e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800'),
      ]) {
        await expectLater(
          KeyPairService.encryptForRecipient(
            data: Uint8List(32),
            recipientPubKeyB64: base64Encode(point),
          ),
          throwsA(anything),
        );
      }
    },
  );

  test(
    'QR encrypted output interoperates with independent recipient and imports safely',
    () async {
      final recipient = vector()['recipient_public_key'] as String;
      await seed(alice);
      final master = Uint8List.fromList(List.generate(32, (i) => i));
      final envelope = await KeyPairService.encryptForRecipient(
        data: master,
        recipientPubKeyB64: recipient,
      );
      // Independent library reconstruction of the receiving side.
      final pair = await crypto.X25519().newKeyPairFromSeed(hex(bob));
      final shared = await crypto.X25519().sharedSecretKey(
        keyPair: pair,
        remotePublicKey: crypto.SimplePublicKey(
          base64Decode(envelope.senderPubKeyB64),
          type: crypto.KeyPairType.x25519,
        ),
      );
      final key =
          await crypto.Hkdf(
            hmac: crypto.Hmac.sha256(),
            outputLength: 32,
          ).deriveKey(
            secretKey: shared,
            nonce: base64Decode(envelope.nonceB64),
            info: utf8.encode('lifeops-ecdh-aes-gcm-v1'),
          );
      expect(
        await crypto.AesGcm.with256bits().decrypt(
          crypto.SecretBox(
            base64Decode(envelope.ciphertextB64),
            nonce: base64Decode(envelope.nonceB64),
            mac: crypto.Mac(base64Decode(envelope.tagB64)),
          ),
          secretKey: key,
        ),
        master,
      );
      await seed(bob);
      await CryptoService.importMasterKeyFromDevice(
        envelope: envelope,
        accountId: 'owner',
      );
      expect(await storage.read(key: 'master_key'), base64Encode(master));
      await CryptoService.importMasterKeyFromDevice(
        envelope: envelope,
        accountId: 'owner',
      );
      await expectLater(
        CryptoService.importMasterKeyFromDevice(
          envelope: envelope,
          accountId: 'other',
        ),
        throwsStateError,
      );
      await expectLater(CryptoService.clearKey(), throwsStateError);
      final replacement = EcdhEncryptResult.fromJson(
        vector()['device_transfer'] as Map<String, dynamic>,
      );
      // Different local key must not be overwritten even by a valid QR envelope.
      await storage.write(
        key: 'master_key',
        value: base64Encode(List.filled(32, 9)),
      );
      await expectLater(
        CryptoService.importMasterKeyFromDevice(
          envelope: replacement,
          accountId: 'owner',
        ),
        throwsA(anything),
      );
      expect(
        await storage.read(key: 'master_key'),
        base64Encode(List.filled(32, 9)),
      );
    },
  );

  test(
    'recovery wire format, password restoration and master preservation',
    () async {
      final payload = await CryptoService.register(
        password: 'test password',
        accountId: 'owner',
      );
      final master = await storage.read(key: 'master_key');
      expect(base64Decode(master!), hasLength(32));
      expect(payload.toJson().keys.toSet(), {
        'salt',
        'encrypted_master_key',
        'nonce',
        'tag',
      });
      expect(
        RecoveryKeyPayload.fromJson(payload.toJson()).toJson(),
        payload.toJson(),
      );
      expect(base64Decode(payload.salt), hasLength(16));
      expect(base64Decode(payload.encryptedMasterKey), hasLength(32));
      expect(base64Decode(payload.nonce), hasLength(12));
      expect(base64Decode(payload.tag), hasLength(16));
      await expectLater(
        CryptoService.register(password: 'other', accountId: 'owner'),
        throwsA(anything),
      );
      await expectLater(
        CryptoService.createRecoveryKeyPayload(
          password: 'other',
          accountId: 'someone',
        ),
        throwsStateError,
      );
      await expectLater(
        CryptoService.createRecoveryKeyPayload(password: 'other'),
        throwsStateError,
      );
      await expectLater(
        CryptoService.restoreFromPassword(
          password: 'wrong',
          payload: payload,
          accountId: 'owner',
        ),
        throwsA(anything),
      );
      expect(await storage.read(key: 'master_key'), master);
      await CryptoService.restoreFromPassword(
        password: 'test password',
        payload: payload,
        accountId: 'owner',
      );
      expect(await storage.read(key: 'master_key'), master);
      await CryptoService.clearKey(accountId: 'owner');
      await CryptoService.restoreFromPassword(
        password: 'test password',
        payload: RecoveryKeyPayload.fromJson(payload.toJson()),
        accountId: 'owner',
      );
      expect(await storage.read(key: 'master_key'), master);
      final rewrapped = await CryptoService.createRecoveryKeyPayload(
        password: 'new password',
        accountId: 'owner',
      );
      expect(rewrapped.salt, isNot(payload.salt));
      expect(await storage.read(key: 'master_key'), master);
      await storage.write(
        key: 'master_key',
        value: base64Encode(List.filled(32, 42)),
      );
      await expectLater(
        CryptoService.restoreFromPassword(
          password: 'test password',
          payload: payload,
          accountId: 'owner',
        ),
        throwsA(anything),
      );
      expect(
        await storage.read(key: 'master_key'),
        base64Encode(List.filled(32, 42)),
      );
    },
    timeout: const Timeout(Duration(minutes: 5)),
  );

  test(
    'legacy key binding requires explicit ownership; concurrent registration preserves winner',
    () async {
      await storage.write(
        key: 'master_key',
        value: base64Encode(List.filled(32, 42)),
      );
      await expectLater(
        CryptoService.createRecoveryKeyPayload(
          password: 'x',
          accountId: 'owner',
        ),
        throwsStateError,
      );
      await CryptoService.bindToAccount(accountId: 'owner');
      await expectLater(
        CryptoService.bindToAccount(accountId: 'other'),
        throwsStateError,
      );
      await CryptoService.clearKey(accountId: 'owner');
      final outcomes = await Future.wait(
        List.generate(3, (_) async {
          try {
            await CryptoService.register(password: 'x', accountId: 'owner');
            return true;
          } catch (_) {
            return false;
          }
        }),
      );
      expect(outcomes.where((v) => v), hasLength(1));
    },
    timeout: const Timeout(Duration(minutes: 2)),
  );

  test(
    'independent Argon2id recovery vector preserves legacy parameters',
    () async {
      final payload = RecoveryKeyPayload.fromJson(
        jsonDecode(
              File('test/security/fixtures/recovery.json').readAsStringSync(),
            )
            as Map<String, dynamic>,
      );
      await CryptoService.restoreFromPassword(
        password: 'LifeOps recovery vector',
        payload: payload,
        accountId: 'owner',
      );
      expect(
        await storage.read(key: 'master_key'),
        base64Encode(List.generate(32, (i) => i)),
      );
    },
  );

  test('malformed recovery/QR and secret-bearing errors fail safely', () async {
    final json =
        jsonDecode(
              File('test/security/fixtures/recovery.json').readAsStringSync(),
            )
            as Map<String, dynamic>;
    final legacy = {...json, 'encryptedMasterKey': json['encrypted_master_key']}
      ..remove('encrypted_master_key');
    expect(RecoveryKeyPayload.fromJson(legacy).toJson(), json);
    final badRecovery = RecoveryKeyPayload.fromJson({
      ...json,
      'salt': base64Encode(List.filled(15, 0)),
    });
    await expectLater(
      CryptoService.restoreFromPassword(
        password: 'not logged',
        payload: badRecovery,
        accountId: 'owner',
      ),
      throwsA(isA<CryptoException>()),
    );
    final badQr = EcdhEncryptResult.fromJson({
      ...vector()['device_transfer'] as Map<String, dynamic>,
      'crypto_version': 'unsupported',
    });
    await expectLater(
      CryptoService.importMasterKeyFromDevice(
        envelope: badQr,
        accountId: 'owner',
      ),
      throwsA(isA<CryptoException>()),
    );
    expect(await CryptoService.hasKey, isFalse);
    expect(
      const CryptoException(
        CryptoErrorCode.decryptionFailed,
        originalError: 'secret',
      ).toString(),
      isNot(contains('secret')),
    );
    expect(
      const KeyPairException(
        KeyPairErrorCode.decryptionFailed,
        originalError: 'secret',
      ).toString(),
      isNot(contains('secret')),
    );
  });

  test('generated data passes actual C# backend validators', () async {
    await seed(alice);
    final service = DPoPService(scope: 'interop');
    await service.initialize();
    const target = 'https://api.example:8443/base/token';
    const resourceTarget = 'https://api.example:8443/base/resource';
    const wsTarget = 'https://api.example:8443/base/ws';
    const token = 'test.access.token';
    final qrVector = vector();
    final encrypted = await KeyPairService.encryptForRecipient(
      data: Uint8List.fromList(List.generate(32, (i) => i)),
      recipientPubKeyB64: qrVector['recipient_public_key'] as String,
    );
    final recovery = await CryptoService.register(
      password: 'interop password',
      accountId: 'owner',
    );
    // Build before creating short-lived proofs, so cold compilation cannot age them out.
    const project = 'test/security/backend_interop/BackendInterop.csproj';
    final build = await Process.run('dotnet', [
      'build',
      project,
      '--nologo',
      '-v:q',
    ]);
    expect(build.exitCode, 0, reason: '${build.stdout}\n${build.stderr}');
    final temp = await Directory('/tmp/opencode').createTemp('crypto-interop-');
    try {
      final file = File('${temp.path}/public-fixtures.json');
      await file.writeAsString(
        jsonEncode({
          'thumbprint': await service.thumbprint,
          'token': token,
          'target': target,
          'resource_target': resourceTarget,
          'ws_target': wsTarget,
          'proof': await service.createProof(
            method: 'POST',
            uri: Uri.parse('$target?q=ignored'),
          ),
          'resource': await service.createProof(
            method: 'GET',
            uri: Uri.parse(resourceTarget),
            accessToken: token,
          ),
          'ws': await service.createWebSocketProof(
            uri: Uri.parse('wss://api.example:8443/base/ws?ignored=1'),
          ),
          'qr': {
            'challenge_id': 'A' * 43,
            'recipient_public_key': qrVector['recipient_public_key'],
            'device_transfer': encrypted.toJson(),
          },
          'qr_vector': {'challenge_id': 'A' * 43, ...qrVector},
          'recovery': recovery.toJson(),
        }),
      );
      final result = await Process.run('dotnet', [
        'run',
        '--no-build',
        '--project',
        project,
        '--',
        file.path,
      ]);
      expect(result.exitCode, 0, reason: '${result.stdout}\n${result.stderr}');
      expect(result.stdout, contains('Production C# validators:'));
    } finally {
      await temp.delete(recursive: true);
    }
  }, timeout: const Timeout(Duration(minutes: 5)));
}
