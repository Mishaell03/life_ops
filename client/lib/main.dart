import 'package:universal_io/io.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:window_manager/window_manager.dart';
import 'package:frontend/core/components/app_size.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:frontend/core/router/app_router.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:frontend/features/login/services/yandex_links.dart';


void main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await ApiConfig.load();
  void openYandexCallback(Uri uri) {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      router.go('/login/yandex', extra: uri);
    });
    WidgetsBinding.instance.ensureVisualUpdate();
  }
  YandexLinks.listen(openYandexCallback);
  if (kIsWeb && Uri.base.path == '/login/yandex' &&
      Uri.base.queryParameters.containsKey('state')) {
    openYandexCallback(Uri.base.replace(fragment: ''));
  }

  if (!kIsWeb && (Platform.isLinux || Platform.isMacOS || Platform.isWindows)) {
    await windowManager.ensureInitialized();

    const windowOption = WindowOptions(
        size: Size(500, 800),
        center: true,
        title: 'LifeOps'
    );

    windowManager.waitUntilReadyToShow(windowOption, () async {
      await windowManager.setMinimumSize(
        const Size(360, 500)
      );

      await windowManager.show();
      await windowManager.focus();
    });
  }
  runApp(const MyApp());
}

class MyApp extends StatelessWidget {
  const MyApp({super.key});

  static const double minSupportedWidth = 300;

  @override
  Widget build(BuildContext context) {
    return MaterialApp.router(
      routerConfig: router,
      debugShowCheckedModeBanner: false,

      builder: (context, child) {
        return AppSize(
          child: child ?? const SizedBox.shrink(),
        );
      },

      localizationsDelegates: const [
        AppLocalizations.delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
      ],
      supportedLocales: AppLocalizations.supportedLocales,

      localeResolutionCallback: (locale, supportedLocales) {
        if (locale == null) return const Locale('en');

        for (var supported in supportedLocales) {
          if (supported.languageCode == locale.languageCode) {
            return supported;
          }
        }

        return const Locale('en');
      },

      onGenerateTitle: (context) => AppLocalizations.of(context)!.appTitle,

      theme: ThemeData(
        scaffoldBackgroundColor: AppColors.black,
        colorScheme: const ColorScheme.dark(
          primary: AppColors.primary,
          secondary: AppColors.accent,
          surface: AppColors.black,
        ),
        appBarTheme: const AppBarTheme(
          backgroundColor: AppColors.black,
          elevation: 0,
          centerTitle: true,
          foregroundColor: AppColors.primary,
        ),
        textTheme: TextTheme(
          displayLarge: AppText.bold_30.copyWith(color: AppColors.primary),
          displayMedium: AppText.bold_24.copyWith(color: AppColors.primary),
          displaySmall: AppText.regular_18.copyWith(color: AppColors.primary),

          bodyLarge: AppText.medium_24a.copyWith(color: AppColors.white),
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
    final t = AppLocalizations.of(context)!;
    return Scaffold(
      appBar: AppBar(
        title: Text(
          t.appTitle,
          style: Theme
              .of(context)
              .textTheme
              .displayMedium,
        ),
      ),
      body: child,
    );
  }
}
