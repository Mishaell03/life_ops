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

  /// No description provided for @appTitle.
  ///
  /// In en, this message translates to:
  /// **'LifeOps'**
  String get appTitle;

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

  /// No description provided for @loginWithTelegram.
  ///
  /// In en, this message translates to:
  /// **'Open Telegram'**
  String get loginWithTelegram;

  /// No description provided for @loginWelcomeTelegramText.
  ///
  /// In en, this message translates to:
  /// **'To authorize, get a code from our Telegram bot'**
  String get loginWelcomeTelegramText;

  /// No description provided for @loginWith.
  ///
  /// In en, this message translates to:
  /// **'Login'**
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
  /// **'Log in with'**
  String get logiWithHelp;

  /// No description provided for @loginScanQr.
  ///
  /// In en, this message translates to:
  /// **'Scan the QR code from your phone in any way convenient for you.'**
  String get loginScanQr;

  /// No description provided for @loginAnotherMethod.
  ///
  /// In en, this message translates to:
  /// **'Log in using another method'**
  String get loginAnotherMethod;

  /// No description provided for @errorTryLater.
  ///
  /// In en, this message translates to:
  /// **'An error has occurred. Try again later'**
  String get errorTryLater;

  /// No description provided for @urlLauncherOpenError.
  ///
  /// In en, this message translates to:
  /// **'Couldn\'t open'**
  String get urlLauncherOpenError;

  /// No description provided for @goRouterOpenError.
  ///
  /// In en, this message translates to:
  /// **'Couldn\'t open the page'**
  String get goRouterOpenError;

  /// No description provided for @smallScreen.
  ///
  /// In en, this message translates to:
  /// **'The window is too small. Increase the window size or open it from another device'**
  String get smallScreen;

  /// No description provided for @serverError.
  ///
  /// In en, this message translates to:
  /// **'Server error, please try again later'**
  String get serverError;

  /// No description provided for @keyPairPrivateKeyNotFound.
  ///
  /// In en, this message translates to:
  /// **'Private key not found. Log in again.'**
  String get keyPairPrivateKeyNotFound;

  /// No description provided for @keyPairPublicKeyInvalid.
  ///
  /// In en, this message translates to:
  /// **'Invalid public key.'**
  String get keyPairPublicKeyInvalid;

  /// No description provided for @keyPairEncryptedDataInvalid.
  ///
  /// In en, this message translates to:
  /// **'Invalid encrypted data.'**
  String get keyPairEncryptedDataInvalid;

  /// No description provided for @keyPairEncryptionFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed to encrypt data.'**
  String get keyPairEncryptionFailed;

  /// No description provided for @keyPairDecryptionFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed to decrypt data.'**
  String get keyPairDecryptionFailed;

  /// No description provided for @keyPairStorageError.
  ///
  /// In en, this message translates to:
  /// **'Failed to access secure storage.'**
  String get keyPairStorageError;

  /// No description provided for @keyPairUnknownError.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong.'**
  String get keyPairUnknownError;

  /// No description provided for @cryptoMasterKeyNotFound.
  ///
  /// In en, this message translates to:
  /// **'Master key not found. Log in again or restore access.'**
  String get cryptoMasterKeyNotFound;

  /// No description provided for @cryptoInvalidMasterKey.
  ///
  /// In en, this message translates to:
  /// **'Invalid master key.'**
  String get cryptoInvalidMasterKey;

  /// No description provided for @cryptoInvalidRecoveryPayload.
  ///
  /// In en, this message translates to:
  /// **'Invalid recovery data.'**
  String get cryptoInvalidRecoveryPayload;

  /// No description provided for @cryptoEncryptionFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed to encrypt data.'**
  String get cryptoEncryptionFailed;

  /// No description provided for @cryptoDecryptionFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed to decrypt data. Check your password.'**
  String get cryptoDecryptionFailed;

  /// No description provided for @cryptoStorageError.
  ///
  /// In en, this message translates to:
  /// **'Failed to access secure storage.'**
  String get cryptoStorageError;

  /// No description provided for @cryptoUnknownError.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong.'**
  String get cryptoUnknownError;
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
