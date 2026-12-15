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
  String get profileTitle => 'Профиль';

  @override
  String get profileName => 'Имя';

  @override
  String get profilePhone => 'Телефон';

  @override
  String get profileEmail => 'Email';

  @override
  String get profileLogout => 'Выйти';

  @override
  String get profileRetry => 'Повторить';

  @override
  String get qrScan => 'Сканировать QR-код LifeOps';

  @override
  String get qrConfirm => 'Подтвердить вход устройства';

  @override
  String get qrWarning =>
      'Подтверждайте только код на устройстве под вашим контролем. Это передаёт доступ к зашифрованным данным. Никогда не подтверждайте коды, присланные другими людьми.';

  @override
  String get qrCancel => 'Отмена';

  @override
  String get qrRescan => 'Сканировать новый код';

  @override
  String get qrInvalid => 'Недействительный QR-код LifeOps';

  @override
  String get qrCamera =>
      'Камера недоступна или доступ запрещён. Разрешите доступ в настройках. Сканирование поддерживается на Android, iOS, macOS и в браузере.';

  @override
  String get qrSessionRequired =>
      'Используйте доверенное устройство с выполненным входом и исходным ключом шифрования. Старые сессии не могут подтверждать вход по QR-коду.';

  @override
  String get qrFailed =>
      'Не удалось войти по QR-коду. Начните с нового кода. Существующие ключи шифрования не заменены.';

  @override
  String get qrConnected =>
      'Вход выполнен. Ключ шифрования безопасно импортирован.';

  @override
  String get qrApproved => 'Вход подтверждён. Проверьте новое устройство.';

  @override
  String get qrNewDevice => 'Новое устройство';

  @override
  String get qrKeyBinding => 'Отпечаток ключа подписи';

  @override
  String get qrWaiting => 'Ожидание подтверждения на доверенном устройстве';

  @override
  String get loginWithTelegram => 'Открыть Telegram';

  @override
  String get loginWelcomeTelegramText =>
      'Для авторизации получите код в нашем Telegram боте';

  @override
  String get loginWelcomePhoneText =>
      'Войдите в аккаунт с помощью номера телефона';

  @override
  String get loginSendCode => 'Отправить код';

  @override
  String get loginResendCode => 'Отправить код повторно';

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
      'Отсканируйте код в LifeOps на доверенном устройстве, где уже выполнен вход';

  @override
  String get loginAnotherMethod => 'Войти другим способом';

  @override
  String get recoveryKey => 'Ключ восстановления';

  @override
  String get recoveryKeyInput => 'Введите пароль';

  @override
  String get recoveryKeyCreate =>
      'Создайте надежный пароль или кодовое слово. Длина ключа должна составлять не менее 8 символов';

  @override
  String get recoveryKeyRestore =>
      'Введите ранее созданный пароль или кодовое слово для восстановления доступа';

  @override
  String get recoveryKeySaveInSecureStorage =>
      'Сохраните ключ в надежном месте. Если вы его потеряете, восстановить аккаунт будет невозможно';

  @override
  String get recoveryKeyCheckBox =>
      'Я понимаю, что при потере пароля восстановить аккаунт будет невозможно';

  @override
  String get success => 'Успешно';

  @override
  String get error => 'Ошибка';

  @override
  String get errorNetwork => 'Нет подключения к интернету';

  @override
  String get errorTimeout => 'Превышено время ожидания запроса';

  @override
  String get errorNotFound => 'Ресурс не найден';

  @override
  String get errorValidation => 'Неверные данные';

  @override
  String get errorUnauthorized => 'Требуется авторизация';

  @override
  String get errorServer => 'Ошибка сервера, попробуйте позже';

  @override
  String get errorInvalidResponse => 'Некорректный ответ сервера';

  @override
  String get errorUnknown => 'Неизвестная ошибка';

  @override
  String get errorIncorrectCodeLength => 'Неверная длина кода';

  @override
  String get errorIncorrectCodeFormat => 'Неверный формат кода';

  @override
  String get errorPasswordTooShort => 'Пароль слишком короткий';

  @override
  String get errorPasswordTooEasy => 'Пароль слишком простой';

  @override
  String get errorSessionTokenNotFound => 'Токен сессии не найден';

  @override
  String get errorEmptyPassword => 'Введите пароль';

  @override
  String get errorTryLater => 'Произошла ошибка. Попробуйте позже';

  @override
  String get errorUrlLauncherOpen => 'Не удалось открыть';

  @override
  String get errorGoRouterOpen => 'Не удалось открыть страницу';

  @override
  String get errorSmallScreen =>
      'Окно слишком маленькое. Увеличьте размер окна или откройте с другого устройства';

  @override
  String get errorKeyPairPrivateKeyNotFound =>
      'Приватный ключ не найден. Войдите заново';

  @override
  String get errorKeyPairPublicKeyInvalid => 'Некорректный публичный ключ';

  @override
  String get errorKeyPairEncryptedDataInvalid =>
      'Некорректно зашифрованные данные';

  @override
  String get errorSomethingIsWrong => 'Что-то пошло не так';

  @override
  String get errorEncryptionFailed => 'Не удалось зашифровать данные';

  @override
  String get errorDecryptionFailed => 'Не удалось расшифровать данные';

  @override
  String get errorSecurityStorage =>
      'Не удалось получить доступ к защищённому хранилищу';

  @override
  String get errorCryptoMasterKeyNotFound =>
      'Ключ шифрования не найден. Войдите заново или восстановите доступ';

  @override
  String get errorCryptoInvalidMasterKey => 'Некорректный мастер-ключ';

  @override
  String get errorCryptoInvalidRecoveryPayload =>
      'Некорректные данные восстановления доступа';

  @override
  String get errorCryptoMasterKeyNotCreated => 'Ключ шифрования не был создан';

  @override
  String get errorCryptoMasterKeyFailedToCreate =>
      'Не удалось создать ключ шифрования';
}
