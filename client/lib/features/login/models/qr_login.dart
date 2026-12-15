import 'dart:convert';

import 'package:frontend/core/security/key_pair.dart';

const qrCryptoVersion = 'ecdh-x25519-hkdf-aes-gcm-v1';

String qrUuid(dynamic value) {
  if (value is! String ||
      !RegExp(
        r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
      ).hasMatch(value) ||
      value == '00000000-0000-0000-0000-000000000000') {
    throw const FormatException('Invalid device or account identifier');
  }
  return value;
}

String _id(dynamic value) {
  if (value is! String ||
      !RegExp(r'^[A-Za-z0-9_-]{43}$').hasMatch(value) ||
      base64Url.encode(base64Url.decode('$value=')).replaceAll('=', '') !=
          value) {
    throw const FormatException('Invalid QR identifier');
  }
  return value;
}

class QrPayload {
  final String challengeId;
  final String deviceId;
  final String thumbprint;
  final String recipientPublicKey;

  const QrPayload._(
    this.challengeId,
    this.deviceId,
    this.thumbprint,
    this.recipientPublicKey,
  );

  factory QrPayload.fromJson(Map<String, dynamic> json) {
    if (json['crypto_version'] != qrCryptoVersion || json.length != 5) {
      throw const FormatException('Unsupported QR payload');
    }
    final key = json['recipient_public_key'] as String;
    KeyPairService.validatePublicKey(key);
    return QrPayload._(
      _id(json['challenge_id']),
      qrUuid(json['device_id']),
      _id(json['jkt']),
      key,
    );
  }

  factory QrPayload.scan(String text) {
    // Only the JSON contract is accepted: never URLs or embedded credentials.
    if (utf8.encode(text).length > 4096) {
      throw const FormatException('QR payload too large');
    }
    try {
      return QrPayload.fromJson(jsonDecode(text) as Map<String, dynamic>);
    } catch (_) {
      throw const FormatException('Invalid LifeOps QR code');
    }
  }

  Map<String, dynamic> toJson() => {
    'challenge_id': challengeId,
    'device_id': deviceId,
    'jkt': thumbprint,
    'recipient_public_key': recipientPublicKey,
    'crypto_version': qrCryptoVersion,
  };
}

class QrChallenge {
  final QrPayload payload;
  final DateTime expiresAt;
  const QrChallenge(this.payload, this.expiresAt);
  String get code => jsonEncode(payload.toJson());
  int get expiresIn =>
      (expiresAt.difference(DateTime.now()).inMilliseconds / 1000).ceil().clamp(
        0,
        120,
      );
}

/// A C# DPoP session and its retained signing-key scope. Never log this object.
class QrSession {
  final String accessToken;
  final String refreshToken;
  final String userId;
  final String sessionId;
  final DateTime expiresAt;
  final String dpopScope;
  final String authBase;

  const QrSession._(
    this.accessToken,
    this.refreshToken,
    this.userId,
    this.sessionId,
    this.expiresAt,
    this.dpopScope,
    this.authBase,
  );

  factory QrSession.fromAuthentication(
    Map<String, dynamic> json, {
    required String dpopScope,
    required String authBase,
  }) {
    final access = json['access_token'];
    final refresh = json['refresh_token'];
    final expiry = DateTime.parse(json['session_expires_at'] as String).toUtc();
    if (json['token_type'] != 'DPoP' ||
        json['recovery_key'] != null ||
        access is! String ||
        access.isEmpty ||
        access.length > 16384 ||
        !RegExp(r'^[\x21-\x7e]+$').hasMatch(access) ||
        refresh is! String ||
        refresh.isEmpty ||
        refresh.length > 4096 ||
        !RegExp(r'^[\x21-\x7e]+$').hasMatch(refresh) ||
        !expiry.isAfter(DateTime.now()) ||
        dpopScope.isEmpty) {
      throw const FormatException('Invalid QR authentication response');
    }
    return QrSession._(
      access,
      refresh,
      qrUuid(json['user_id']),
      qrUuid(json['session_id']),
      expiry,
      dpopScope,
      authBase,
    );
  }

  /// Consistency checks on a response received over configured TLS, NOT JWT
  /// signature verification. Authorization/trust remains enforced by AuthService.
  void checkBinding(String thumbprint) {
    try {
      final parts = accessToken.split('.');
      if (parts.length != 3) throw const FormatException();
      final claims =
          jsonDecode(
                utf8.decode(base64Url.decode(base64Url.normalize(parts[1]))),
              )
              as Map<String, dynamic>;
      if (claims['sub'] != userId ||
          claims['sid'] != sessionId ||
          (claims['cnf'] as Map)['jkt'] != thumbprint ||
          claims['exp'] is! int ||
          (claims['exp'] as int) <=
              DateTime.now().millisecondsSinceEpoch ~/ 1000) {
        throw const FormatException();
      }
    } catch (_) {
      throw const FormatException(
        'Invalid session key binding or expired access token',
      );
    }
  }

  Map<String, dynamic> toJson() => {
    'access_token': accessToken,
    'refresh_token': refreshToken,
    'token_type': 'DPoP',
    'user_id': userId,
    'session_id': sessionId,
    'session_expires_at': expiresAt.toIso8601String(),
    'dpop_scope': dpopScope,
    'auth_base': authBase,
  };

  factory QrSession.fromJson(Map<String, dynamic> json) =>
      QrSession.fromAuthentication(
        json,
        dpopScope: json['dpop_scope'] as String,
        authBase: json['auth_base'] as String,
      );
}
