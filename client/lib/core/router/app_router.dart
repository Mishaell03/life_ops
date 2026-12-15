import 'package:frontend/features/login/login_page.dart';
import 'package:frontend/features/login/widgets/create_recovery_key.dart';
import 'package:frontend/features/login/widgets/qr_login.dart';
import 'package:frontend/features/login/widgets/qr_approve.dart';
import 'package:frontend/features/login/widgets/telegram_login.dart';
import 'package:frontend/features/login/widgets/phone_login.dart';
import 'package:frontend/features/profile/profile_page.dart';
import 'package:go_router/go_router.dart';
import 'package:universal_io/io.dart';

final bool isMobile = Platform.isIOS || Platform.isAndroid;

final GoRouter router = GoRouter(
  initialLocation: '/login',
  routes: [
    GoRoute(
      path: '/profile',
      name: 'Profile',
      builder: (context, state) => const LoginPage(child: ProfilePage()),
      routes: [
        GoRoute(
          path: 'qr',
          name: 'ProfileQr',
          builder: (context, state) => const LoginPage(
            child: QrApprovalPage(returnRoute: 'Profile'),
          ),
        ),
      ],
    ),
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
            return LoginPage(child: LoginTelegram());
          },
        ),
        GoRoute(
          path: 'yandex',
          name: 'LoginYandex',
          builder: (context, state) {
            return LoginPage(child: LoginTelegram(
              yandexCallback: state.extra is Uri
                  ? state.extra as Uri
                  : Uri.base.resolve(state.uri.toString()),
            ));
          },
        ),
        GoRoute(
          path: 'phone',
          name: 'LoginPhone',
          builder: (context, state) {
            return LoginPage(child: LoginPhone());
          },
        ),
        GoRoute(
          path: 'qr',
          name: 'LoginQr',
          builder: (context, state) {
            return LoginPage(child: LoginQr());
          },
        ),
        GoRoute(
          path: 'qr-approve',
          name: 'QrApprove',
          builder: (context, state) => const LoginPage(child: QrApprovalPage()),
        ),
        GoRoute(
          path: 'create-recovery-key',
          name: 'CreateRecoveryKey',
          builder: (context, state) {
            return LoginPage(child: RecoveryKey(mode: RecoveryKeyMode.create));
          },
        ),
        GoRoute(
          path: 'restore-recovery-key',
          name: 'RestoreRecoveryKey',
          builder: (context, state) {
            return LoginPage(child: RecoveryKey(mode: RecoveryKeyMode.restore));
          },
        ),
      ],
    ),
  ],
);
