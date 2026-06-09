enum ApiErrorCode {
  networkError,
  timeout,
  invalidResponse,
  unauthorized,
  forbidden,
  notFound,
  validationError,
  serverError,
  unknown,
  conflict,
  upgradeRequired,
  tooManyRequests,
}

class ApiException implements Exception {
  final ApiErrorCode code;
  final int? statusCode;
  final String message;
  final Object? originalError;
  final StackTrace? stackTrace;

  ApiException({
    required this.code,
    required this.message,
    this.statusCode,
    this.originalError,
    this.stackTrace,
  });

  @override
  String toString() {
    return 'ApiException(code: $code, message: $message, statusCode: $statusCode)';
  }
}
