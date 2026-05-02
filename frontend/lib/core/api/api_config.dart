class ApiConfig {
    static const String baseURL = 'http://localhost:8000/api';
    static const timeout = Duration(seconds: 30);

    static const String login = '$baseURL/auth/login';
}