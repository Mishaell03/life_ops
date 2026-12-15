import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/security/key_lock.dart';
import 'package:frontend/core/security/session.dart';
import 'package:frontend/features/login/models/qr_login.dart';

/// DPoP credentials, separate from legacy opaque sessions; no implicit migration.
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
        message: 'Stored session is invalid or expired; sign in again.',
        backendCode: 'QR_SESSION_INVALID',
      );
    }
  });

  static Future<void> save(QrSession session) => KeyLock.run(() async {
    // Replace credentials only after successful authentication. Keys are separate.
    await _storage.write(key: _key, value: jsonEncode(session.toJson()));
    try {
      await SessionService.drop();
    } catch (_) {
      // The new DPoP session is already committed and must not be discarded
      // because cleanup of an unused legacy token failed.
    }
  });

  // Delete only the specified session, never a newer login or encryption keys.
  static Future<void> discard(String sessionId) => KeyLock.run(() async {
    final value = await _storage.read(key: _key);
    if (value != null &&
        (jsonDecode(value) as Map<String, dynamic>)['session_id'] ==
            sessionId) {
      await _storage.delete(key: _key);
    }
  });

  // Explicit logout can remove expired/corrupt credentials, but not a new login.
  static Future<void> discardInvalid() => KeyLock.run(() async {
    final value = await _storage.read(key: _key);
    if (value == null) return;
    try {
      QrSession.fromJson(jsonDecode(value) as Map<String, dynamic>);
      return;
    } catch (_) {
      await _storage.delete(key: _key);
    }
  });
}
