import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/intl.dart' as intl;

import 'app_localizations_en.dart';
import 'app_localizations_ru.dart';

// ignore_for_file: type=lint

/// Callers can lookup localized strings with an instance of AppLocalizations
/// returned by `AppLocalizations.of(context)`.
///
/// Applications need to include `AppLocalizations.delegate()` in their app's
/// `localizationDelegates` list, and the locales they support in the app's
/// `supportedLocales` list. For example:
///
/// ```dart
/// import 'l10n/app_localizations.dart';
///
/// return MaterialApp(
///   localizationsDelegates: AppLocalizations.localizationsDelegates,
///   supportedLocales: AppLocalizations.supportedLocales,
///   home: MyApplicationHome(),
/// );
/// ```
///
/// ## Update pubspec.yaml
///
/// Please make sure to update your pubspec.yaml to include the following
/// packages:
///
/// ```yaml
/// dependencies:
///   # Internationalization support.
///   flutter_localizations:
///     sdk: flutter
///   intl: any # Use the pinned version from flutter_localizations
///
///   # Rest of dependencies
/// ```
///
/// ## iOS Applications
///
/// iOS applications define key application metadata, including supported
/// locales, in an Info.plist file that is built into the application bundle.
/// To configure the locales supported by your app, you’ll need to edit this
/// file.
///
/// First, open your project’s ios/Runner.xcworkspace Xcode workspace file.
/// Then, in the Project Navigator, open the Info.plist file under the Runner
/// project’s Runner folder.
///
/// Next, select the Information Property List item, select Add Item from the
/// Editor menu, then select Localizations from the pop-up menu.
///
/// Select and expand the newly-created Localizations item then, for each
/// locale your application supports, add a new item and select the locale
/// you wish to add from the pop-up menu in the Value field. This list should
/// be consistent with the languages listed in the AppLocalizations.supportedLocales
/// property.
abstract class AppLocalizations {
  AppLocalizations(String locale)
    : localeName = intl.Intl.canonicalizedLocale(locale.toString());

  final String localeName;

  static AppLocalizations? of(BuildContext context) {
    return Localizations.of<AppLocalizations>(context, AppLocalizations);
  }

  static const LocalizationsDelegate<AppLocalizations> delegate =
      _AppLocalizationsDelegate();

  /// A list of this localizations delegate along with the default localizations
  /// delegates.
  ///
  /// Returns a list of localizations delegates containing this delegate along with
  /// GlobalMaterialLocalizations.delegate, GlobalCupertinoLocalizations.delegate,
  /// and GlobalWidgetsLocalizations.delegate.
  ///
  /// Additional delegates can be added by appending to this list in
  /// MaterialApp. This list does not have to be used at all if a custom list
  /// of delegates is preferred or required.
  static const List<LocalizationsDelegate<dynamic>> localizationsDelegates =
      <LocalizationsDelegate<dynamic>>[
        delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
      ];

  /// A list of this localizations delegate's supported locales.
  static const List<Locale> supportedLocales = <Locale>[
    Locale('en'),
    Locale('ru'),
  ];

  /// No description provided for @profileTitle.
  ///
  /// In en, this message translates to:
  /// **'Profile'**
  String get profileTitle;

  /// No description provided for @profileName.
  ///
  /// In en, this message translates to:
  /// **'Name'**
  String get profileName;

  /// No description provided for @profilePhone.
  ///
  /// In en, this message translates to:
  /// **'Phone'**
  String get profilePhone;

  /// No description provided for @profileEmail.
  ///
  /// In en, this message translates to:
  /// **'Email'**
  String get profileEmail;

  /// No description provided for @profileLogout.
  ///
  /// In en, this message translates to:
  /// **'Sign out'**
  String get profileLogout;

  /// No description provided for @profileRetry.
  ///
  /// In en, this message translates to:
  /// **'Retry'**
  String get profileRetry;

  /// No description provided for @appTitle.
  ///
  /// In en, this message translates to:
  /// **'LifeOps'**
  String get appTitle;

  /// No description provided for @qrScan.
  ///
  /// In en, this message translates to:
  /// **'Scan a LifeOps QR code'**
  String get qrScan;

  /// No description provided for @qrConfirm.
  ///
  /// In en, this message translates to:
  /// **'Approve device sign-in'**
  String get qrConfirm;

  /// No description provided for @qrWarning.
  ///
  /// In en, this message translates to:
  /// **'Only approve a QR code displayed on a device you control. This transfers access to your encrypted data. Never approve codes sent by someone else.'**
  String get qrWarning;

  /// No description provided for @qrCancel.
  ///
  /// In en, this message translates to:
  /// **'Cancel'**
  String get qrCancel;

  /// No description provided for @qrRescan.
  ///
  /// In en, this message translates to:
  /// **'Scan a new code'**
  String get qrRescan;

  /// No description provided for @qrInvalid.
  ///
  /// In en, this message translates to:
  /// **'Invalid LifeOps QR code'**
  String get qrInvalid;

  /// No description provided for @qrCamera.
  ///
  /// In en, this message translates to:
  /// **'Camera unavailable or permission denied. Enable camera access in settings. Scanning is supported on Android, iOS, macOS and web.'**
  String get qrCamera;

  /// No description provided for @qrSessionRequired.
  ///
  /// In en, this message translates to:
  /// **'Use a signed-in trusted device with its original encryption key. Legacy sessions cannot approve QR sign-ins.'**
  String get qrSessionRequired;

  /// No description provided for @qrFailed.
  ///
  /// In en, this message translates to:
  /// **'QR authentication failed. Start with a new code. Existing encryption keys have not been replaced.'**
  String get qrFailed;

  /// No description provided for @qrConnected.
  ///
  /// In en, this message translates to:
  /// **'Signed in. Your encryption key was imported securely.'**
  String get qrConnected;

  /// No description provided for @qrApproved.
  ///
  /// In en, this message translates to:
  /// **'Device sign-in approved. Check the new device.'**
  String get qrApproved;

  /// No description provided for @qrNewDevice.
  ///
  /// In en, this message translates to:
  /// **'New device'**
  String get qrNewDevice;

  /// No description provided for @qrKeyBinding.
  ///
  /// In en, this message translates to:
  /// **'Signing key fingerprint'**
  String get qrKeyBinding;

  /// No description provided for @qrWaiting.
  ///
  /// In en, this message translates to:
  /// **'Waiting for approval on your trusted device'**
  String get qrWaiting;

  /// No description provided for @loginWithTelegram.
  ///
  /// In en, this message translates to:
  /// **'Open Telegram'**
  String get loginWithTelegram;

  /// No description provided for @loginWelcomeTelegramText.
  ///
  /// In en, this message translates to:
  /// **'To sign in, get a code from our Telegram bot'**
  String get loginWelcomeTelegramText;

  /// No description provided for @loginWelcomePhoneText.
  ///
  /// In en, this message translates to:
  /// **'Sign in using your phone number'**
  String get loginWelcomePhoneText;

  /// No description provided for @loginSendCode.
  ///
  /// In en, this message translates to:
  /// **'Send code'**
  String get loginSendCode;

  /// No description provided for @loginResendCode.
  ///
  /// In en, this message translates to:
  /// **'Resend code'**
  String get loginResendCode;

  /// No description provided for @loginWith.
  ///
  /// In en, this message translates to:
  /// **'Sign In'**
  String get loginWith;

  /// No description provided for @loginConfirm.
  ///
  /// In en, this message translates to:
  /// **'Confirm'**
  String get loginConfirm;

  /// No description provided for @loginInputCode.
  ///
  /// In en, this message translates to:
  /// **'Enter the code'**
  String get loginInputCode;

  /// No description provided for @logiWithHelp.
  ///
  /// In en, this message translates to:
  /// **'Sign in with'**
  String get logiWithHelp;

  /// No description provided for @loginScanQr.
  ///
  /// In en, this message translates to:
  /// **'Scan this code in LifeOps on your trusted, signed-in device'**
  String get loginScanQr;

  /// No description provided for @loginAnotherMethod.
  ///
  /// In en, this message translates to:
  /// **'Use another sign-in method'**
  String get loginAnotherMethod;

  /// No description provided for @recoveryKey.
  ///
  /// In en, this message translates to:
  /// **'Recovery Key'**
  String get recoveryKey;

  /// No description provided for @recoveryKeyInput.
  ///
  /// In en, this message translates to:
  /// **'Enter your password'**
  String get recoveryKeyInput;

  /// No description provided for @recoveryKeyCreate.
  ///
  /// In en, this message translates to:
  /// **'Create a strong password or passphrase. The recovery key must be at least 8 characters long.'**
  String get recoveryKeyCreate;

  /// No description provided for @recoveryKeyRestore.
  ///
  /// In en, this message translates to:
  /// **'Enter the previously created password or code word to restore access'**
  String get recoveryKeyRestore;

  /// No description provided for @recoveryKeySaveInSecureStorage.
  ///
  /// In en, this message translates to:
  /// **'Store the recovery key in a safe place. If you lose it, you will not be able to recover your account.'**
  String get recoveryKeySaveInSecureStorage;

  /// No description provided for @recoveryKeyCheckBox.
  ///
  /// In en, this message translates to:
  /// **'I understand that if I lose this password, I will not be able to recover my account.'**
  String get recoveryKeyCheckBox;

  /// No description provided for @success.
  ///
  /// In en, this message translates to:
  /// **'Success'**
  String get success;

  /// No description provided for @error.
  ///
  /// In en, this message translates to:
  /// **'Error'**
  String get error;

  /// No description provided for @errorNetwork.
  ///
  /// In en, this message translates to:
  /// **'No internet connection'**
  String get errorNetwork;

  /// No description provided for @errorTimeout.
  ///
  /// In en, this message translates to:
  /// **'Request timed out'**
  String get errorTimeout;

  /// No description provided for @errorNotFound.
  ///
  /// In en, this message translates to:
  /// **'Resource not found'**
  String get errorNotFound;

  /// No description provided for @errorValidation.
  ///
  /// In en, this message translates to:
  /// **'Invalid input data'**
  String get errorValidation;

  /// No description provided for @errorUnauthorized.
  ///
  /// In en, this message translates to:
  /// **'Authorization required'**
  String get errorUnauthorized;

  /// No description provided for @errorServer.
  ///
  /// In en, this message translates to:
  /// **'Server error. Please try again later.'**
  String get errorServer;

  /// No description provided for @errorInvalidResponse.
  ///
  /// In en, this message translates to:
  /// **'Invalid server response'**
  String get errorInvalidResponse;

  /// No description provided for @errorUnknown.
  ///
  /// In en, this message translates to:
  /// **'Unknown error'**
  String get errorUnknown;

  /// No description provided for @errorIncorrectCodeLength.
  ///
  /// In en, this message translates to:
  /// **'Incorrect code length'**
  String get errorIncorrectCodeLength;

  /// No description provided for @errorIncorrectCodeFormat.
  ///
  /// In en, this message translates to:
  /// **'Incorrect code format'**
  String get errorIncorrectCodeFormat;

  /// No description provided for @errorPasswordTooShort.
  ///
  /// In en, this message translates to:
  /// **'Password is too short'**
  String get errorPasswordTooShort;

  /// No description provided for @errorPasswordTooEasy.
  ///
  /// In en, this message translates to:
  /// **'Password is too easy'**
  String get errorPasswordTooEasy;

  /// No description provided for @errorSessionTokenNotFound.
  ///
  /// In en, this message translates to:
  /// **'Session token not found'**
  String get errorSessionTokenNotFound;

  /// No description provided for @errorEmptyPassword.
  ///
  /// In en, this message translates to:
  /// **'Enter your password'**
  String get errorEmptyPassword;

  /// No description provided for @errorTryLater.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong. Please try again later.'**
  String get errorTryLater;

  /// No description provided for @errorUrlLauncherOpen.
  ///
  /// In en, this message translates to:
  /// **'Failed to open'**
  String get errorUrlLauncherOpen;

  /// No description provided for @errorGoRouterOpen.
  ///
  /// In en, this message translates to:
  /// **'Failed to open the page'**
  String get errorGoRouterOpen;

  /// No description provided for @errorSmallScreen.
  ///
  /// In en, this message translates to:
  /// **'The window is too small. Please enlarge it or use another device.'**
  String get errorSmallScreen;

  /// No description provided for @errorKeyPairPrivateKeyNotFound.
  ///
  /// In en, this message translates to:
  /// **'Private key not found. Please sign in again.'**
  String get errorKeyPairPrivateKeyNotFound;

  /// No description provided for @errorKeyPairPublicKeyInvalid.
  ///
  /// In en, this message translates to:
  /// **'Invalid public key'**
  String get errorKeyPairPublicKeyInvalid;

  /// No description provided for @errorKeyPairEncryptedDataInvalid.
  ///
  /// In en, this message translates to:
  /// **'Invalid encrypted data'**
  String get errorKeyPairEncryptedDataInvalid;

  /// No description provided for @errorSomethingIsWrong.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong'**
  String get errorSomethingIsWrong;

  /// No description provided for @errorEncryptionFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed to encrypt data'**
  String get errorEncryptionFailed;

  /// No description provided for @errorDecryptionFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed to decrypt data'**
  String get errorDecryptionFailed;

  /// No description provided for @errorSecurityStorage.
  ///
  /// In en, this message translates to:
  /// **'Failed to access secure storage'**
  String get errorSecurityStorage;

  /// No description provided for @errorCryptoMasterKeyNotFound.
  ///
  /// In en, this message translates to:
  /// **'Encryption key not found. Please sign in again or recover access.'**
  String get errorCryptoMasterKeyNotFound;

  /// No description provided for @errorCryptoInvalidMasterKey.
  ///
  /// In en, this message translates to:
  /// **'Invalid master key'**
  String get errorCryptoInvalidMasterKey;

  /// No description provided for @errorCryptoInvalidRecoveryPayload.
  ///
  /// In en, this message translates to:
  /// **'Invalid recovery data'**
  String get errorCryptoInvalidRecoveryPayload;

  /// No description provided for @errorCryptoMasterKeyNotCreated.
  ///
  /// In en, this message translates to:
  /// **'Encryption key was not created'**
  String get errorCryptoMasterKeyNotCreated;

  /// No description provided for @errorCryptoMasterKeyFailedToCreate.
  ///
  /// In en, this message translates to:
  /// **'Couldn\'t create an encryption key'**
  String get errorCryptoMasterKeyFailedToCreate;
}

class _AppLocalizationsDelegate
    extends LocalizationsDelegate<AppLocalizations> {
  const _AppLocalizationsDelegate();

  @override
  Future<AppLocalizations> load(Locale locale) {
    return SynchronousFuture<AppLocalizations>(lookupAppLocalizations(locale));
  }

  @override
  bool isSupported(Locale locale) =>
      <String>['en', 'ru'].contains(locale.languageCode);

  @override
  bool shouldReload(_AppLocalizationsDelegate old) => false;
}

AppLocalizations lookupAppLocalizations(Locale locale) {
  // Lookup logic when only language code is specified.
  switch (locale.languageCode) {
    case 'en':
      return AppLocalizationsEn();
    case 'ru':
      return AppLocalizationsRu();
  }

  throw FlutterError(
    'AppLocalizations.delegate failed to load unsupported locale "$locale". This is likely '
    'an issue with the localizations generation tool. Please file an issue '
    'on GitHub with a reproducible sample app and the gen-l10n configuration '
    'that was used.',
  );
}
