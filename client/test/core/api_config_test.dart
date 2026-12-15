import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/features/login/services/qr_login.dart';

class _EnvBundle extends CachingAssetBundle {
  final String source;
  _EnvBundle(this.source);

  @override
  Future<ByteData> load(String key) async {
    expect(key, '.env');
    return ByteData.sublistView(Uint8List.fromList(utf8.encode(source)));
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test(
    'bundled configuration supplies independent HTTP and WebSocket bases',
    () async {
      await ApiConfig.load(
        bundle: _EnvBundle('''
# Only public configuration
AUTH_BASE_URL="https://api.example/gateway"
AUTH_BASE_WS='wss://socket.example/entry'
DEVICE_NAME=LifeOps-device
'''),
      );
      const httpOverride = String.fromEnvironment('AUTH_BASE_URL');
      const wsOverride = String.fromEnvironment('AUTH_BASE_WS');
      final httpBase = httpOverride.isEmpty
          ? 'https://api.example/gateway'
          : httpOverride;
      final wsBase = wsOverride.isEmpty
          ? 'wss://socket.example/entry'
          : wsOverride;
      expect(ApiConfig.loginQr, '$wsBase/auth/qr');
      expect(ApiConfig.loginQrTransfer, '$httpBase/auth/qr/approve');
      expect(ApiConfig.sessionRefresh, '$httpBase/session/refresh');
      expect(QrLoginService().authBase, httpBase);
      expect(QrLoginService().wsBase, wsBase);
      expect(QrApprovalService().authBase, httpBase);
    },
  );

  test(
    'malformed configuration fails without exposing values or replacing config',
    () async {
      await ApiConfig.load(
        bundle: _EnvBundle('AUTH_BASE_URL=https://safe.example'),
      );
      final previous = ApiConfig.qrAuthBase;
      for (final source in [
        'DO_NOT_LOG',
        'bad key=DO_NOT_LOG',
        'AUTH_BASE_URL="DO_NOT_LOG',
      ]) {
        await expectLater(
          ApiConfig.load(bundle: _EnvBundle(source)),
          throwsA(
            isA<FormatException>().having(
              (e) => e.toString(),
              'safe message',
              isNot(contains('DO_NOT_LOG')),
            ),
          ),
        );
        expect(ApiConfig.qrAuthBase, previous);
      }
    },
  );

  test(
    'application can read its bundled env without command-line defines',
    () async {
      await ApiConfig.load();
      expect(Uri.parse(ApiConfig.qrAuthBase).hasAuthority, isTrue);
      expect(Uri.parse(ApiConfig.qrWebSocketBase).hasAuthority, isTrue);
    },
  );
}
