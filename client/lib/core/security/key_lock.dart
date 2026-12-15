import 'dart:async';

/// Serializes secure-store read/modify/write operations in the current isolate.
/// All cryptographic services must be used from one application isolate; secure
/// storage does not provide cross-isolate/process compare-and-set operations.
class KeyLock {
  static Future<void> _tail = Future<void>.value();
  static final _zoneKey = Object();

  static Future<T> run<T>(Future<T> Function() action) {
    final inherited = Zone.current[_zoneKey];
    if (inherited is _Lease && inherited.active) return action();
    final result = _tail.then((_) async {
      final lease = _Lease();
      try {
        return await runZoned(action, zoneValues: {_zoneKey: lease});
      } finally {
        lease.active = false;
      }
    });
    _tail = result.then<void>((_) {}, onError: (Object _, StackTrace _) {});
    return result;
  }
}

class _Lease {
  bool active = true;
}
