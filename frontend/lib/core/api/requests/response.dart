import 'dart:convert';

import 'package:frontend/core/api/api_exception.dart';

class ResponseHandler {
  static Map<String, dynamic> request(
      int statusCode,
      String body,
      String? defaultError,
      ) {
    final dynamic responseData;

    try {
      responseData = body.isEmpty ? <String, dynamic>{} : jsonDecode(body);
    } on FormatException catch (e, st) {
      throw ApiException(
        code: ApiErrorCode.invalidResponse,
        statusCode: statusCode,
        message: defaultError ?? 'Invalid server response',
        originalError: e,
        stackTrace: st,
      );
    }

    if (statusCode >= 200 && statusCode < 300) {
      if (responseData is Map<String, dynamic>) {
        return responseData;
      }

      throw ApiException(
        code: ApiErrorCode.invalidResponse,
        statusCode: statusCode,
        message: defaultError ?? 'Invalid server response',
        originalError: responseData,
      );
    }

    final errorData = _extractMessage(
      statusCode,
      responseData,
      defaultError,
    );

    throw ApiException(
      code: errorData.code,
      statusCode: statusCode,
      message: errorData.message,
      originalError: responseData,
    );
  }

  static _ParsedApiError _extractMessage(
      int statusCode,
      dynamic responseData,
      String? defaultError,
      ) {
    final apiCode = _codeFromStatus(statusCode);

    if (responseData is Map<String, dynamic>) {
      final detail = responseData['detail'];

      // FastAPI 422:
      // {
      //   "detail": [
      //     {
      //       "msg": "Field required"
      //     }
      //   ]
      // }
      if (detail is List && detail.isNotEmpty) {
        final firstError = detail.first;

        if (firstError is Map<String, dynamic>) {
          final msg = firstError['msg'];

          return _ParsedApiError(
            code: ApiErrorCode.validationError,
            message: msg is String && msg.trim().isNotEmpty
                ? msg
                : defaultError ?? 'Validation error',
          );
        }

        return _ParsedApiError(
          code: ApiErrorCode.validationError,
          message: defaultError ?? 'Validation error',
        );
      }

      // норм ошибка
      if (detail is Map<String, dynamic>) {
        final backendCode = detail['code'];
        final backendMessage = detail['message'];

        final message = backendMessage is String && backendMessage.trim().isNotEmpty
            ? backendMessage
            : defaultError ?? 'Server error';

        return _ParsedApiError(
          code: apiCode,
          message: backendCode is String && backendCode.trim().isNotEmpty
              ? '$message ($backendCode)'
              : message,
        );
      }

      final message = responseData['message'];
      if (message is String && message.trim().isNotEmpty) {
        return _ParsedApiError(
          code: apiCode,
          message: message,
        );
      }

      final error = responseData['error'];
      if (error is String && error.trim().isNotEmpty) {
        return _ParsedApiError(
          code: apiCode,
          message: error,
        );
      }
    }

    return _ParsedApiError(
      code: apiCode,
      message: defaultError ?? 'Server error',
    );
  }

  static ApiErrorCode _codeFromStatus(int statusCode) {
    switch (statusCode) {
      case 400:
      case 422:
        return ApiErrorCode.validationError;

      case 401:
        return ApiErrorCode.unauthorized;

      case 403:
        return ApiErrorCode.forbidden;

      case 404:
        return ApiErrorCode.notFound;

      case 408:
        return ApiErrorCode.timeout;

      case 409:
        return ApiErrorCode.conflict;

      case 426:
        return ApiErrorCode.upgradeRequired;

      case 429:
        return ApiErrorCode.tooManyRequests;

      case >= 500:
        return ApiErrorCode.serverError;

      default:
        return ApiErrorCode.unknown;
    }
  }
}

class _ParsedApiError {
  final ApiErrorCode code;
  final String message;

  const _ParsedApiError({
    required this.code,
    required this.message,
  });
}