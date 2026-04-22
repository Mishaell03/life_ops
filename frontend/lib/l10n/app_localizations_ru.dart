// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for Russian (`ru`).
class AppLocalizationsRu extends AppLocalizations {
  AppLocalizationsRu([String locale = 'ru']) : super(locale);

  @override
  String get appTitle => 'LifeOps';

  @override
  String get loginWithTelegram => 'Открыть Telegram';

  @override
  String get loginWelcomeTelegramText =>
      'Для авторизации получите код в нашем Telegram боте';

  @override
  String get loginWith => 'Вход';

  @override
  String get loginConfirm => 'Подтвердить';

  @override
  String get loginInputCode => 'Введиите код';

  @override
  String get logiWithHelp => 'Войти с помощью';
}
