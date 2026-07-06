import 'dart:convert';

import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/errors/app_exception.dart';

class WsResponseHandler {
  static Map<String, dynamic> parse(dynamic message, {String? defaultError}) {
    if (message is! String) {
      throw AppException(code: AppErrorCode.invalidResponse);
    }

    final dynamic responseData;

    try {
      responseData = jsonDecode(message);
    } on FormatException {
      throw AppException(code: AppErrorCode.invalidResponse);
    }

    final detail = responseData['detail'];

    if (detail is Map<String, dynamic>) {
      final backendCode = detail['code'];
      final backendMessage = detail['message'];

      throw ApiException(
        backendCode: backendCode is String ? backendCode : null,
        message: backendMessage is String && backendMessage.trim().isNotEmpty
            ? backendMessage
            : defaultError ?? 'WebSocket error',
        originalError: responseData,
      );
    }
    return responseData;
  }
}
