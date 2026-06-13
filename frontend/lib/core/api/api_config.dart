class ApiConfig {
    static const String _baseURL = 'http://127.0.0.1:8000/api/v1';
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
    static const String loginQr = '$_baseURL/login/qr';
    static const String loginQrTransfer = '$_baseURL/login/qr/device-transfer';

    // Ключи шифрования
    static const String recoveryKey = '$_baseURL/recovery-key';
}