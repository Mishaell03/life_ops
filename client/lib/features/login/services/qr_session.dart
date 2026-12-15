import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/key_lock.dart';
import 'package:frontend/core/security/session.dart';
import 'package:frontend/features/login/models/qr_login.dart';

/// Separate from legacy opaque sessions; no migration/guessing of old credentials.
/// The single secure-storage write retains tokens and their signing-key scope.
class QrSessionStore {
  static const _storage = FlutterSecureStorage();
  static const _key = 'qr_dpop_session_v1';

  static Future<QrSession?> read() => KeyLock.run(() async {
    String? value;
    try {
      value = await _storage.read(key: _key);
    } catch (_) {
      throw ApiException(
        message: 'Secure session storage could not be read.',
        backendCode: 'QR_SESSION_STORAGE_UNAVAILABLE',
      );
    }
    if (value == null) return null;
    try {
      return QrSession.fromJson(jsonDecode(value) as Map<String, dynamic>);
    } catch (_) {
      throw ApiException(
        message:
            'Stored QR session is invalid or expired; sign out explicitly.',
        backendCode: 'QR_SESSION_INVALID',
      );
    }
  });

  static Future<void> ensureEmpty() => KeyLock.run(() async {
    bool exists;
    try {
      exists =
          await _storage.read(key: _key) != null ||
          await SessionService.read() != null;
    } catch (_) {
      throw ApiException(
        message: 'Secure session storage could not be read.',
        backendCode: 'QR_SESSION_STORAGE_UNAVAILABLE',
      );
    }
    if (exists) {
      throw ApiException(
        message: 'An existing session must not be replaced by QR login.',
        backendCode: 'QR_SESSION_EXISTS',
      );
    }
  });

  static Future<void> save(QrSession session) => KeyLock.run(() async {
    await ensureEmpty();
    await _storage.write(key: _key, value: jsonEncode(session.toJson()));
  });

  /// Temporary recovery action, only after explicit user confirmation.
  /// Does not revoke the server session or remove any cryptographic material.
  static Future<void> clearLegacySession() => KeyLock.run(() async {
    try {
      if (await _storage.read(key: _key) != null) {
        throw ApiException(
          message: 'A modern QR session cannot be cleared by this action.',
          backendCode: 'QR_SESSION_EXISTS',
        );
      }
      await SessionService.drop();
    } on ApiException {
      rethrow;
    } catch (_) {
      throw ApiException(
        message: 'The legacy session could not be cleared.',
        backendCode: 'QR_SESSION_STORAGE_UNAVAILABLE',
      );
    }
  });

  // Only for cancellation of this flow's own incomplete local credential commit.
  static Future<void> discard(String sessionId) => KeyLock.run(() async {
    final value = await _storage.read(key: _key);
    if (value != null &&
        (jsonDecode(value) as Map<String, dynamic>)['session_id'] ==
            sessionId) {
      await _storage.delete(key: _key);
    }
  });
}
