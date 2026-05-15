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
  String get success => 'Успешно';

  @override
  String get error => 'Ошибка';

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

  @override
  String get loginScanQr =>
      'Отсканируйте QR-код с телефона любым удобным для вас способом.';

  @override
  String get loginAnotherMethod => 'Войти другим способом';

  @override
  String get errorTryLater => 'Произошла ошибка. Попробуйте позже';

  @override
  String get urlLauncherOpenError => 'Не удалось открыть';

  @override
  String get goRouterOpenError => 'Не удалось открыть страницу';

  @override
  String get smallScreen =>
      'Окно слишком маленькое. Увеличьте размер окна или откройте с другого устройства';

  @override
  String get serverError => 'Ошибка сервера, попробуйте позже';

  @override
  String get keyPairPrivateKeyNotFound =>
      'Приватный ключ не найден. Войдите заново.';

  @override
  String get keyPairPublicKeyInvalid => 'Некорректный публичный ключ.';

  @override
  String get keyPairEncryptedDataInvalid =>
      'Некорректные зашифрованные данные.';

  @override
  String get keyPairEncryptionFailed => 'Не удалось зашифровать данные.';

  @override
  String get keyPairDecryptionFailed => 'Не удалось расшифровать данные.';

  @override
  String get keyPairStorageError =>
      'Не удалось получить доступ к защищённому хранилищу.';

  @override
  String get keyPairUnknownError => 'Что-то пошло не так.';

  @override
  String get cryptoMasterKeyNotFound =>
      'Мастер-ключ не найден. Войдите заново или восстановите доступ.';

  @override
  String get cryptoInvalidMasterKey => 'Некорректный мастер-ключ.';

  @override
  String get cryptoInvalidRecoveryPayload =>
      'Некорректные данные восстановления.';

  @override
  String get cryptoEncryptionFailed => 'Не удалось зашифровать данные.';

  @override
  String get cryptoDecryptionFailed =>
      'Не удалось расшифровать данные. Проверьте пароль.';

  @override
  String get cryptoStorageError =>
      'Не удалось получить доступ к защищённому хранилищу.';

  @override
  String get cryptoUnknownError => 'Что-то пошло не так.';
}
