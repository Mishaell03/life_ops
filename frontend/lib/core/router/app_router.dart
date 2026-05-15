import 'package:frontend/features/login/login_page.dart';
import 'package:frontend/features/login/widgets/qr_login.dart';
import 'package:frontend/features/login/widgets/telegram_login.dart';
import 'package:go_router/go_router.dart';

final GoRouter router = GoRouter(
  initialLocation: '/login/telegram',
  routes: [
    GoRoute(
      path: '/login',
      // name: 'LoginTelegram',
      builder: (context, state) {
        return LoginPage(child: LoginTelegram());
      },
      routes: [
        GoRoute(
          path: 'telegram',
          builder: (context, state) {
            return LoginPage(child: LoginTelegram());
          },
          name: 'LoginTelegram',
        ),
        GoRoute(
          path: 'qr',
          builder: (context, state) {
            return LoginPage(child: LoginQr());
          },
          name: 'LoginQr',
        ),
      ],
    ),
  ],
);
