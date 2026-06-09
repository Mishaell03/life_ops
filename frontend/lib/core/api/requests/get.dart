import 'package:universal_io/io.dart';
import 'dart:async';
import 'package:http/http.dart' as http;

import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/api_exception.dart';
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
    } on TimeoutException catch (e, st) {
      throw ApiException(
        code: ApiErrorCode.timeout,
        message: error ?? 'Request timeout',
        originalError: e,
        stackTrace: st,
      );
    } on SocketException catch (e, st) {
      throw ApiException(
        code: ApiErrorCode.networkError,
        message: error ?? 'No internet connection',
        originalError: e,
        stackTrace: st,
      );
    } catch (e, st) {
      throw ApiException(
        code: ApiErrorCode.unknown,
        message: error ?? 'Request failed',
        originalError: e,
        stackTrace: st,
      );
    }
  }
}
