import 'package:frontend/main.dart';
import 'package:frontend/pages/auth/login.dart';
import 'package:go_router/go_router.dart';

final GoRouter router = GoRouter(
  initialLocation: '/',
  routes: [
    GoRoute(
        path: '/',
        builder: (context, state) => const MainScreen(child: LoginPage()),
        name: 'login'
    ),
  ],
);
