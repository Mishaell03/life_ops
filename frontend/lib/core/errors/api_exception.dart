class ApiException implements Exception {
  final int? statusCode;
  final String message;
  final String? backendCode;
  final Object? originalError;
  final StackTrace? stackTrace;

  ApiException({
    required this.message,
    this.backendCode,
    this.statusCode,
    this.originalError,
    this.stackTrace,
  });

  @override
  String toString() {
    return message;
  }
}
