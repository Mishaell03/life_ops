import 'package:flutter/material.dart';
import 'package:frontend/components/theme.dart';
import 'package:frontend/routers/app_router.dart';

void main() {
  runApp(const MyApp());
}

class MyApp extends StatelessWidget {
  const MyApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp.router(
      routerConfig: router,
      theme: ThemeData(
        scaffoldBackgroundColor: AppColors.black,
        colorScheme: const ColorScheme.dark(
          primary: AppColors.primary,
          secondary: AppColors.accent,
          background: AppColors.black,
        ),
        appBarTheme: const AppBarTheme(
          backgroundColor: AppColors.black,
          elevation: 0,
          centerTitle: true,
          foregroundColor: AppColors.primary,
        ),
        textTheme: TextTheme(
          displayLarge: AppText.bold_28.copyWith(color: AppColors.primary),
          displayMedium: AppText.bold_24.copyWith(color: AppColors.primary),
          displaySmall: AppText.regular_18.copyWith(color: AppColors.primary),

          bodyLarge: AppText.regular_24a.copyWith(color: AppColors.white),
          bodyMedium: AppText.regular_18a.copyWith(color: AppColors.white),
          bodySmall: AppText.light_14a.copyWith(color: AppColors.white),
        ),

      ),
    );
  }
}

class MainScreen extends StatelessWidget {
  final Widget child;

  const MainScreen({super.key, required this.child});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text('LifeOps', style: Theme.of(context).textTheme.displayMedium)),
      body: child,
    );
  }
}
