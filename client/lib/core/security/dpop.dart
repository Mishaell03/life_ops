import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:pointycastle/export.dart';

import 'key_lock.dart';

/// Retain the same instance/scope for a session, including refresh and linking.
/// Scope is an opaque local session/account slot, never a password or token.
class DPoPService {
  DPoPService({required String scope}) : _key = 'dpop_p256_v1_${_scope(scope)}';

  static const _storage = FlutterSecureStorage();
  static final _curve = ECDomainParameters('secp256r1');
  final String _key;

  static String _scope(String value) {
    if (value.isEmpty) throw ArgumentError('A nonempty key scope is required');
    return _b64(SHA256Digest().process(Uint8List.fromList(utf8.encode(value))));
  }

  static String _b64(List<int> bytes) =>
      base64UrlEncode(bytes).replaceAll('=', '');
  static Uint8List _bytes(BigInt n) => Uint8List.fromList(
    List.generate(
      32,
      (i) => ((n >> (8 * (31 - i))) & BigInt.from(255)).toInt(),
    ),
  );
  static Uint8List _random(int length) {
    final random = Random.secure();
    return Uint8List.fromList(
      List.generate(length, (_) => random.nextInt(256)),
    );
  }

  Future<ECPrivateKey> _load({required bool create}) async {
    final stored = await _storage.read(key: _key);
    if (stored != null) {
      // Corruption is a hard failure, never an excuse to rotate a bound key.
      final Uint8List bytes;
      try {
        bytes = base64Url.decode(base64Url.normalize(stored));
      } on FormatException {
        // Decoder errors can contain the input: never expose stored scalars.
        throw StateError('Invalid stored DPoP key');
      }
      if (bytes.length != 32 || _b64(bytes) != stored) {
        throw StateError('Invalid stored DPoP key');
      }
      final d = BigInt.parse(
        bytes.map((v) => v.toRadixString(16).padLeft(2, '0')).join(),
        radix: 16,
      );
      if (d <= BigInt.zero || d >= _curve.n) {
        throw StateError('Invalid stored DPoP key');
      }
      return ECPrivateKey(d, _curve);
    }
    if (!create) throw StateError('DPoP key not initialized');
    final random = FortunaRandom()..seed(KeyParameter(_random(32)));
    final generator = ECKeyGenerator()
      ..init(ParametersWithRandom(ECKeyGeneratorParameters(_curve), random));
    final key = generator.generateKeyPair().privateKey as ECPrivateKey;
    await _storage.write(key: _key, value: _b64(_bytes(key.d!)));
    return key;
  }

  static Map<String, String> _jwk(ECPrivateKey key) {
    final q = _curve.G * key.d!;
    return {
      'crv': 'P-256',
      'kty': 'EC',
      'x': _b64(_bytes(q!.x!.toBigInteger()!)),
      'y': _b64(_bytes(q.y!.toBigInteger()!)),
    };
  }

  /// Explicit initialization only. Proof generation never silently creates keys.
  Future<void> initialize() => KeyLock.run(() async {
    await _load(create: true);
  });
  Future<Map<String, String>> get publicJwk =>
      KeyLock.run(() async => _jwk(await _load(create: false)));
  Future<String> get thumbprint async => _b64(
    SHA256Digest().process(
      Uint8List.fromList(utf8.encode(jsonEncode(await publicJwk))),
    ),
  );

  /// HTTP(S) request URI without query/fragment; preserves external path/port.
  static String targetUri(Uri uri, {bool webSocket = false}) {
    var scheme = uri.scheme;
    if (webSocket && scheme == 'wss') scheme = 'https';
    if (webSocket && scheme == 'ws') scheme = 'http';
    if (!{'http', 'https'}.contains(scheme) ||
        uri.host.isEmpty ||
        uri.userInfo.isNotEmpty) {
      throw ArgumentError('Expected an absolute HTTP(S) URI without userinfo');
    }
    final value = uri
        .replace(scheme: scheme, path: uri.path.isEmpty ? '/' : uri.path)
        .toString();
    return value.split(RegExp('[?#]')).first;
  }

  Future<String> createProof({
    required String method,
    required Uri uri,
    String? accessToken,
  }) {
    if (!RegExp(r"^[!#$%&'*+.^_`|~0-9A-Za-z-]+$").hasMatch(method)) {
      throw ArgumentError('Invalid HTTP method');
    }
    if (accessToken != null &&
        (accessToken.isEmpty || accessToken.codeUnits.any((c) => c > 127))) {
      throw ArgumentError('Expected a nonempty ASCII access token');
    }
    final htu = targetUri(uri);
    return KeyLock.run(() async {
      final key = await _load(create: false);
      final header = {'typ': 'dpop+jwt', 'alg': 'ES256', 'jwk': _jwk(key)};
      final payload = <String, Object>{
        'jti': _b64(_random(32)),
        'iat': DateTime.now().toUtc().millisecondsSinceEpoch ~/ 1000,
        'htm': method,
        'htu': htu,
        if (accessToken != null)
          'ath': _b64(
            SHA256Digest().process(
              Uint8List.fromList(ascii.encode(accessToken)),
            ),
          ),
      };
      final input =
          '${_b64(utf8.encode(jsonEncode(header)))}.${_b64(utf8.encode(jsonEncode(payload)))}';
      final signer = ECDSASigner(SHA256Digest(), HMac(SHA256Digest(), 64))
        ..init(true, PrivateKeyParameter<ECPrivateKey>(key));
      final signature =
          signer.generateSignature(Uint8List.fromList(ascii.encode(input)))
              as ECSignature;
      final proof =
          '$input.${_b64([..._bytes(signature.r), ..._bytes(signature.s)])}';
      if (proof.length > 4096) {
        throw ArgumentError('DPoP proof exceeds backend limit');
      }
      return proof;
    });
  }

  Future<String> createWebSocketProof({required Uri uri}) => createProof(
    method: 'GET',
    uri: Uri.parse(targetUri(uri, webSocket: true)),
  );
}
