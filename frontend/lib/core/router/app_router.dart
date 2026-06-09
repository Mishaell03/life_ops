import 'package:frontend/features/login/login_page.dart';
import 'package:frontend/features/login/widgets/qr_login.dart';
import 'package:frontend/features/login/widgets/telegram_login.dart';
import 'package:go_router/go_router.dart';
import 'package:universal_io/io.dart';

final bool isMobile = Platform.isIOS || Platform.isAndroid;

final GoRouter router = GoRouter(
  initialLocation: '/login',
  routes: [
    GoRoute(
      path: '/login',
      redirect: (context, state) {
        if (state.uri.path == '/login') {
          return isMobile ? '/login/telegram' : '/login/qr';
        }
        return null;
      },
      routes: [
        GoRoute(
          path: 'telegram',
          name: 'LoginTelegram',
          builder: (context, state) {
            return LoginPage(
              child: LoginTelegram(),
            );
          },
        ),
        GoRoute(
          path: 'qr',
          name: 'LoginQr',
          builder: (context, state) {
            return LoginPage(
              child: LoginQr(),
            );
          },
        ),
      ],
    ),
  ],
);