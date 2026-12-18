// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get profileTitle => 'Profile';

  @override
  String get profileName => 'Name';

  @override
  String get profilePhone => 'Phone';

  @override
  String get profileEmail => 'Email';

  @override
  String get profileLogout => 'Sign out';

  @override
  String get profileRetry => 'Retry';

  @override
  String get appTitle => 'LifeOps';

  @override
  String get qrScan => 'Scan a LifeOps QR code';

  @override
  String get qrConfirm => 'Approve device sign-in';

  @override
  String get qrWarning =>
      'Only approve a QR code displayed on a device you control. This transfers access to your encrypted data. Never approve codes sent by someone else.';

  @override
  String get qrCancel => 'Cancel';

  @override
  String get qrRescan => 'Scan a new code';

  @override
  String get qrInvalid => 'Invalid LifeOps QR code';

  @override
  String get qrCamera =>
      'Camera unavailable or permission denied. Enable camera access in settings. Scanning is supported on Android, iOS, macOS and web.';

  @override
  String get qrSessionRequired =>
      'Use a signed-in trusted device with its original encryption key. Legacy sessions cannot approve QR sign-ins.';

  @override
  String get qrFailed =>
      'QR authentication failed. Start with a new code. Existing encryption keys have not been replaced.';

  @override
  String get qrConnected =>
      'Signed in. Your encryption key was imported securely.';

  @override
  String get qrApproved => 'Device sign-in approved. Check the new device.';

  @override
  String get qrNewDevice => 'New device';

  @override
  String get qrKeyBinding => 'Signing key fingerprint';

  @override
  String get qrWaiting => 'Waiting for approval on your trusted device';

  @override
  String get loginWithTelegram => 'Open Telegram';

  @override
  String get loginWelcomeTelegramText =>
      'To sign in, get a code from our Telegram bot';

  @override
  String get loginWelcomePhoneText => 'Sign in using your phone number';

  @override
  String get loginSendCode => 'Send code';

  @override
  String get loginResendCode => 'Resend code';

  @override
  String get loginWith => 'Sign In';

  @override
  String get loginConfirm => 'Confirm';

  @override
  String get loginInputCode => 'Enter the code';

  @override
  String get logiWithHelp => 'Sign in with';

  @override
  String get loginScanQr =>
      'Scan this code in LifeOps on your trusted, signed-in device';

  @override
  String get loginAnotherMethod => 'Use another sign-in method';

  @override
  String get recoveryKey => 'Recovery Key';

  @override
  String get recoveryKeyInput => 'Enter your password';

  @override
  String get recoveryKeyCreate =>
      'Create a strong password or passphrase. The recovery key must be at least 8 characters long.';

  @override
  String get recoveryKeyRestore =>
      'Enter the previously created password or code word to restore access';

  @override
  String get recoveryKeySaveInSecureStorage =>
      'Store the recovery key in a safe place. If you lose it, you will not be able to recover your account.';

  @override
  String get recoveryKeyCheckBox =>
      'I understand that if I lose this password, I will not be able to recover my account.';

  @override
  String get success => 'Success';

  @override
  String get error => 'Error';

  @override
  String get errorNetwork => 'No internet connection';

  @override
  String get errorTimeout => 'Request timed out';

  @override
  String get errorNotFound => 'Resource not found';

  @override
  String get errorValidation => 'Invalid input data';

  @override
  String get errorUnauthorized => 'Authorization required';

  @override
  String get errorServer => 'Server error. Please try again later.';

  @override
  String get errorInvalidResponse => 'Invalid server response';

  @override
  String get errorUnknown => 'Unknown error';

  @override
  String get errorIncorrectCodeLength => 'Incorrect code length';

  @override
  String get errorIncorrectCodeFormat => 'Incorrect code format';

  @override
  String get errorPasswordTooShort => 'Password is too short';

  @override
  String get errorPasswordTooEasy => 'Password is too easy';

  @override
  String get errorSessionTokenNotFound => 'Session token not found';

  @override
  String get errorEmptyPassword => 'Enter your password';

  @override
  String get errorTryLater => 'Something went wrong. Please try again later.';

  @override
  String get errorUrlLauncherOpen => 'Failed to open';

  @override
  String get errorGoRouterOpen => 'Failed to open the page';

  @override
  String get errorSmallScreen =>
      'The window is too small. Please enlarge it or use another device.';

  @override
  String get errorKeyPairPrivateKeyNotFound =>
      'Private key not found. Please sign in again.';

  @override
  String get errorKeyPairPublicKeyInvalid => 'Invalid public key';

  @override
  String get errorKeyPairEncryptedDataInvalid => 'Invalid encrypted data';

  @override
  String get errorSomethingIsWrong => 'Something went wrong';

  @override
  String get errorEncryptionFailed => 'Failed to encrypt data';

  @override
  String get errorDecryptionFailed => 'Failed to decrypt data';

  @override
  String get errorSecurityStorage => 'Failed to access secure storage';

  @override
  String get errorCryptoMasterKeyNotFound =>
      'Encryption key not found. Please sign in again or recover access.';

  @override
  String get errorCryptoInvalidMasterKey => 'Invalid master key';

  @override
  String get errorCryptoInvalidRecoveryPayload => 'Invalid recovery data';

  @override
  String get errorCryptoMasterKeyNotCreated => 'Encryption key was not created';

  @override
  String get errorCryptoMasterKeyFailedToCreate =>
      'Couldn\'t create an encryption key';
}
