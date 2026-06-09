import 'package:universal_io/io.dart';
import 'dart:async';
import 'dart:convert';
import 'package:http/http.dart' as http;

import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/api/api_exception.dart';
import 'package:frontend/core/api/requests/response.dart';

class PostJsonService {
  static Future<Map<String, dynamic>> request({
    required String url,
    required Map<String, dynamic> data,
    String? token,
    String? error,
  }) async {
    try {
      final uri = Uri.parse(url);
      final response = await http
          .post(
            uri,
            headers: {
              'Content-Type': 'application/json',
              'Accept': 'application/json',
              if (token != null) 'Authorization': 'Bearer $token',
            },
            body: jsonEncode(data),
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

class PostUploadFile {
  final String fieldName;
  final String path;

  PostUploadFile({required this.fieldName, required this.path});
}

class PostFormDataService {
  static Future<Map<String, dynamic>> request({
    required String url,
    Map<String, dynamic> data = const {},
    List<PostUploadFile> files = const [],
    String? token,
    String? error,
  }) async {
    try {
      final uri = Uri.parse(url);
      final request = http.MultipartRequest('POST', uri);

      request.headers.addAll({
        'Accept': 'application/json',
        if (token != null) 'Authorization': 'Bearer $token',
      });

      data.forEach((key, value) {
        if (value != null) {
          request.fields[key] = value.toString();
        }
      });

      for (final file in files) {
        request.files.add(
          await http.MultipartFile.fromPath(file.fieldName, file.path),
        );
      }

      final response = await request.send().timeout(ApiConfig.uploadTimeout);
      final responseBody = await response.stream.bytesToString().timeout(ApiConfig.timeout);

      return ResponseHandler.request(response.statusCode, responseBody, error);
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
