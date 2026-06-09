class ApiConfig {
    static const String baseURL = 'http://localhost:8000/api/v1';
    static const timeout = Duration(seconds: 30);
    static const timeoutConnect = Duration(seconds: 10);
    static const uploadTimeout = Duration(minutes: 2);

    // внешние ссылки
    static const String bot = 'https://t.me/lifeops_servece_bot?start=';

    // Сессии
    static const String sessionDevice = '$baseURL/session/device';
    static const String sessionBootstrap = '$baseURL/session/bootstrap';
    static const String sessionRefresh = '$baseURL/session/refresh';

    // Авторизация
    static const String loginTg = '$baseURL/login/tg';
    static const String loginQr = '$baseURL/login/qr';
    static const String loginQrTransfer = '$baseURL/login/qr/device-transfer';

    // Ключи шифрования
    static const String recoveryKey = '$baseURL/recovery-key';
}