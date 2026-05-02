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
      );
    }

    final message = _extractMessage(responseData, defaultError);

    throw ApiException(
      code: _codeFromStatus(statusCode),
      statusCode: statusCode,
      message: message,
    );
  }

  static String _extractMessage(dynamic responseData, String? defaultError) {
    if (responseData is Map<String, dynamic>) {
      final message = responseData['message'];

      if (message is String && message.trim().isNotEmpty) {
        return message;
      }

      final error = responseData['error'];

      if (error is String && error.trim().isNotEmpty) {
        return error;
      }
    }

    return defaultError ?? 'Server error';
  }

  static ApiErrorCode _codeFromStatus(int statusCode) {
    switch (statusCode) {
      case 400:
        return ApiErrorCode.validationError;
      case 401:
        return ApiErrorCode.unauthorized;
      case 403:
        return ApiErrorCode.forbidden;
      case 404:
        return ApiErrorCode.notFound;
      case >= 500:
        return ApiErrorCode.serverError;
      default:
        return ApiErrorCode.unknown;
    }
  }
}
