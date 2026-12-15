class ApiConfig {
  static const String _baseURL = String.fromEnvironment(
    'AUTH_BASE_URL',
    defaultValue: 'http://127.0.0.1:8000/api/v1',
  );
  static const String _baseWS = String.fromEnvironment(
    'AUTH_BASE_WS',
    defaultValue: 'ws://127.0.0.1:8000/api/v1',
  );
  static const timeout = Duration(seconds: 30);
  static const timeoutConnect = Duration(seconds: 10);
  static const uploadTimeout = Duration(minutes: 2);

  // внешние ссылки
  static const String bot = 'https://t.me/lifeops_servece_bot?start=';

  // Сессии
  static const String sessionDevice = '$_baseURL/session/device';
  static const String sessionBootstrap = '$_baseURL/session/bootstrap';
  static const String sessionRefresh = '$_baseURL/session/refresh';

  // Авторизация
  static const String loginTg = '$_baseURL/login/tg';
  static const String qrAuthBase = _baseURL;
  static const String qrWebSocketBase = _baseWS;
  static const String loginQr = '$_baseWS/auth/qr';
  static const String loginQrTransfer = '$_baseURL/auth/qr/approve';

  // Ключи шифрования
  static const String recoveryKey = '$_baseURL/recovery-key';
}
