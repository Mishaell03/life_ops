// import 'dart:async';
//
// import 'package:frontend/core/api/api_config.dart';
// import 'package:frontend/core/errors/api_exception.dart';
// import 'package:frontend/core/errors/app_exception.dart';
// import 'package:web_socket_channel/web_socket_channel.dart';
//
// class WsService {
//   final WebSocketChannel _channel;
//   late final StreamController<Map<String, dynamic>> _messagesController;
//   StreamSubscription<dynamic>? _channelSubstraction;
//   bool _isClosed = false;
//   bool _isAuthprized = false;
//
//   WsService._(this._channel) {
//     _messagesController = StreamController<Map<String, dynamic>>.broadcast();
//     // _channelSubstraction = _channel.stream.listen(
//     //   _handleRawMessage,
//     //   onError: _handleChannelError,
//     //   onDone: _handleChannelDone
//     // );
//   }
//
//   static Future<WsService> connect({
//     required String url,
//     Map<String, dynamic>? query,
//     String? error,
//   }) async {
//     try {
//       final baseUri = Uri.parse(url);
//
//       final queryParameters = <String, String>{...baseUri.queryParameters};
//
//       if (query != null) {
//         for (final entry in query.entries) {
//           if (entry.value != null) {
//             queryParameters[entry.key] = entry.value.toString();
//           }
//         }
//       }
//
//       // replace(
//       //   queryParameters: query == null
//       //       ? null
//       //       : {
//       //           for (final entry in query.entries)
//       //             if (entry.value != null) entry.key: entry.value.toString(),
//       //         },
//       // );
//
//       final channel = WebSocketChannel.connect(uri);
//
//       await channel.ready.timeout(ApiConfig.timeoutConnect);
//
//       return WsService._(channel);
//     } on TimeoutException {
//       throw AppException(code: AppErrorCode.timeout);
//     } on WebSocketChannelException {
//       throw AppException(code: AppErrorCode.networkError);
//     } on ApiException {
//       rethrow;
//     } on AppException {
//       rethrow;
//     } catch (_) {
//       throw AppException(code: AppErrorCode.unknown);
//     }
//   }
// }
