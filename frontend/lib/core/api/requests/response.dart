import 'dart:convert';
import 'package:frontend/core/errors/api_exception.dart';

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
      statusCode: statusCode,
      backendCode: errorData.backendCode,
      message: errorData.message,
      originalError: responseData,
    );
  }

  static _ParsedApiError _extractMessage(
      int statusCode,
      dynamic responseData,
      String? defaultError,
      ) {

    if (responseData is Map<String, dynamic>) {
      final detail = responseData['detail'];

      // стандартная FastAPI 422
      if (detail is List && detail.isNotEmpty) {
        final firstError = detail.first;

        if (firstError is Map<String, dynamic>) {
          final msg = firstError['msg'];

          return _ParsedApiError(
            message: msg is String && msg.trim().isNotEmpty
                ? msg
                : defaultError ?? 'Validation error',
          );
        }

        return _ParsedApiError(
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
          backendCode: backendCode is String ? backendCode : null,
          message: message,
        );
      }

      final message = responseData['message'];
      if (message is String && message.trim().isNotEmpty) {
        return _ParsedApiError(
          message: message,
        );
      }

      final error = responseData['error'];
      if (error is String && error.trim().isNotEmpty) {
        return _ParsedApiError(
          message: error,
        );
      }
    }

    return _ParsedApiError(
      message: defaultError ?? 'Server error',
    );
  }
}

class _ParsedApiError {
  final String? backendCode;
  final String message;

  const _ParsedApiError({
    this.backendCode,
    required this.message,
  });
}