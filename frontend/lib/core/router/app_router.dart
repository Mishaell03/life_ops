import 'package:frontend/features/login/login_page.dart';
import 'package:go_router/go_router.dart';

final GoRouter router = GoRouter(
  initialLocation: '/',
  routes: [
    GoRoute(
        path: '/',
        builder: (context, state) => const LoginPage(),
        name: 'login'
    ),
  ],
);
