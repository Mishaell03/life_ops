class ApiConfig {
    static const String baseURL = 'http://localhost:8000/api';
    static const timeout = Duration(seconds: 30);

    static const String bot = 'https://t.me/lifeops_servece_bot?start=';
    static const String login = '$baseURL/auth/login';
}