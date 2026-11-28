import 'package:frontend/core/errors/app_exception.dart';
import 'package:universal_io/io.dart';
import 'dart:async';
import 'package:http/http.dart' as http;

import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/api/requests/response.dart';

class GetService {
  static Future<Map<String, dynamic>> request({
    required String url,
    Map<String, dynamic>? query,
    String? token,
    String? error,
  }) async {
    try {
      final uri = Uri.parse(url).replace(
        queryParameters: query == null
            ? null
            : {
                for (final entry in query.entries)
                  if (entry.value != null) entry.key: entry.value.toString(),
              },
      );
      final response = await http
          .get(
            uri,
            headers: {
              'Accept': 'application/json',
              if (token != null) 'Authorization': 'Bearer $token',
            },
          )
          .timeout(ApiConfig.timeout);

      return ResponseHandler.request(response.statusCode, response.body, error);
    } on ApiException {
      rethrow;
    } on TimeoutException {
      throw AppException(
        code: AppErrorCode.timeout,
      );
    } on SocketException {
      throw AppException(
          code: AppErrorCode.networkError
      );
    }
  }
}
