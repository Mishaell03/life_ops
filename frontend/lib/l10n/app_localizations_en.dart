// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get appTitle => 'LifeOps';

  @override
  String get success => 'Success';

  @override
  String get error => 'Error';

  @override
  String get loginWithTelegram => 'Open Telegram';

  @override
  String get loginWelcomeTelegramText =>
      'To authorize, get a code from our Telegram bot';

  @override
  String get loginWith => 'Login';

  @override
  String get loginConfirm => 'Confirm';

  @override
  String get loginInputCode => 'Enter the code';

  @override
  String get logiWithHelp => 'Log in with';

  @override
  String get loginScanQr =>
      'Scan the QR code from your phone in any way convenient for you.';

  @override
  String get loginAnotherMethod => 'Log in using another method';

  @override
  String get errorTryLater => 'An error has occurred. Try again later';

  @override
  String get urlLauncherOpenError => 'Couldn\'t open';

  @override
  String get goRouterOpenError => 'Couldn\'t open the page';

  @override
  String get smallScreen =>
      'The window is too small. Increase the window size or open it from another device';

  @override
  String get serverError => 'Server error, please try again later';

  @override
  String get keyPairPrivateKeyNotFound =>
      'Private key not found. Log in again.';

  @override
  String get keyPairPublicKeyInvalid => 'Invalid public key.';

  @override
  String get keyPairEncryptedDataInvalid => 'Invalid encrypted data.';

  @override
  String get keyPairEncryptionFailed => 'Failed to encrypt data.';

  @override
  String get keyPairDecryptionFailed => 'Failed to decrypt data.';

  @override
  String get keyPairStorageError => 'Failed to access secure storage.';

  @override
  String get keyPairUnknownError => 'Something went wrong.';

  @override
  String get cryptoMasterKeyNotFound =>
      'Master key not found. Log in again or restore access.';

  @override
  String get cryptoInvalidMasterKey => 'Invalid master key.';

  @override
  String get cryptoInvalidRecoveryPayload => 'Invalid recovery data.';

  @override
  String get cryptoEncryptionFailed => 'Failed to encrypt data.';

  @override
  String get cryptoDecryptionFailed =>
      'Failed to decrypt data. Check your password.';

  @override
  String get cryptoStorageError => 'Failed to access secure storage.';

  @override
  String get cryptoUnknownError => 'Something went wrong.';
}
