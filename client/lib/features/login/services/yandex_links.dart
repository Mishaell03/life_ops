import 'dart:async';

import 'package:app_links/app_links.dart';
import 'package:flutter/foundation.dart';
import 'package:frontend/features/login/services/yandex_login.dart';

class YandexLinks {
  static StreamSubscription<Uri>? _subscription;

  static void listen(void Function(Uri) onCallback) {
    if (kIsWeb || _subscription != null) return;
    _subscription = AppLinks().uriLinkStream.listen((uri) {
      if (YandexLoginService.isAppCallback(uri)) onCallback(uri);
    }, onError: (Object _) {
      // Не логируем callback URL: он содержит одноразовый код.
    });
  }
}
