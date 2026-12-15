import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:flutter_svg/flutter_svg.dart';
import 'package:go_router/go_router.dart';

import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/features/login/widgets/code_boxes.dart';
import 'package:frontend/features/login/widgets/phone_input_formatter.dart';
import 'package:frontend/features/login/services/phone_login.dart';
import 'package:frontend/features/login/services/yandex_login.dart';
import 'package:frontend/l10n/app_localizations.dart';

typedef SendPhoneCode = Future<void> Function({
required String phone,
required String language,
});

typedef VerifyPhoneCode = Future<void> Function({
required String phone,
required String code,
required String language,
});

class LoginPhone extends StatefulWidget {
  const LoginPhone({
    super.key,
     this.onSendCode,
     this.onVerifyCode,
  });

  final SendPhoneCode? onSendCode;
  final VerifyPhoneCode? onVerifyCode;

  @override
  State<LoginPhone> createState() => _LoginPhone();
}

class _LoginPhone extends State<LoginPhone> {
  final _service = PhoneLoginService();
  String _phone = '';
  String _code = '';

  String? _sentPhone;
  String? _completedCode;

  int _otpVersion = 0;

  bool _isSending = false;
  bool _isVerifying = false;

  bool get _isBusy => _isSending || _isVerifying;

  String get _normalizedPhone =>
      PhoneInputFormatter.normalize(_phone);

  bool get _isPhoneValid =>
      PhoneInputFormatter.isValid(_phone);

  bool get _isCodeSent => _sentPhone != null;

  bool get _canVerify =>
      !_isBusy &&
          _isCodeSent &&
          _code.isNotEmpty &&
          _code == _completedCode &&
          _sentPhone == _normalizedPhone;

  Future<void> _sendCode() async {
    if (_isBusy || !_isPhoneValid) return;

    final t = AppLocalizations.of(context)!;
    final phone = _normalizedPhone;
    final language = Localizations.localeOf(context).languageCode;

    setState(() {
      _isSending = true;
    });

    try {
      await (widget.onSendCode ?? _service.sendCode)(
        phone: phone,
        language: language,
      );

      if (!mounted) return;

      setState(() {
        _sentPhone = phone;
        _code = '';
        _completedCode = null;
        _otpVersion++;
      });
    } on ApiException catch (e) {
      if (!mounted) return;

      AppNotice.error(
        context,
        title: e.backendCode != null
            ? '${t.error}: ${e.backendCode}'
            : t.error,
        message: e.message,
      );
    } catch (e) {
      if (!mounted) return;

      AppNotice.error(
        context,
        message: t.errorTryLater,
      );
    } finally {
      if (mounted) {
        setState(() {
          _isSending = false;
        });
      }
    }
  }

  Future<void> _verifyCode() async {
    if (!_canVerify) return;

    final t = AppLocalizations.of(context)!;
    final language = Localizations.localeOf(context).languageCode;

    setState(() {
      _isVerifying = true;
    });

    try {
      if (widget.onVerifyCode != null) {
        await widget.onVerifyCode!(phone: _sentPhone!, code: _code, language: language);
      } else {
        final response = await _service.verifyCode(
          phone: _sentPhone!, code: _code, language: language,
        );
        if (!mounted) return;
        context.goNamed(response.isNewAccount ? 'CreateRecoveryKey' : 'RestoreRecoveryKey');
      }
    } on ApiException catch (e) {
      if (!mounted) return;

      AppNotice.error(
        context,
        title: e.backendCode != null
            ? '${t.error}: ${e.backendCode}'
            : t.error,
        message: e.message,
      );
    } catch (e) {
      if (!mounted) return;

      AppNotice.error(
        context,
        message: t.errorTryLater,
      );
    } finally {
      if (mounted) {
        setState(() {
          _isVerifying = false;
        });
      }
    }
  }

  Future<void> _loginYandex() async {
    if (_isBusy) return;
    setState(() { _isSending = true; });
    try {
      await YandexLoginService.start(language: Localizations.localeOf(context).languageCode);
    } on ApiException catch (e) {
      if (mounted) AppNotice.error(
        context,
        title: e.backendCode == null ? null : '${AppLocalizations.of(context)!.error}: ${e.backendCode}',
        message: e.message,
      );
    } catch (_) {
      if (mounted) AppNotice.error(context, message: AppLocalizations.of(context)!.errorTryLater);
    } finally {
      if (mounted) setState(() { _isSending = false; });
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    final width = MediaQuery.sizeOf(context).width;
    final isMore460 = width >= 460;

    return Center(
      child: SingleChildScrollView(
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Column(
              children: [
                Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    Text(
                      t.appTitle,
                      style: Theme.of(context).textTheme.displayLarge,
                    ),
                    const SizedBox(width: 5),
                    Container(
                      decoration: BoxDecoration(
                        color: AppColors.whiteSecondary.withValues(
                          alpha: 0.4,
                        ),
                        borderRadius: BorderRadius.circular(10),
                      ),
                      alignment: Alignment.center,
                      height: 33,
                      width: 33,
                      child: Text(
                        'ID',
                        style: AppText.bold_19,
                      ),
                    ),
                  ],
                ),

                const SizedBox(height: 25),

                Text(
                  t.loginWelcomePhoneText,
                  textAlign: TextAlign.center,
                  style: AppText.medium_18a.copyWith(
                    color: AppColors.white,
                  ),
                ),

                const SizedBox(height: 20),

                // PHONE INPUT

                TextField(
                  enabled: !_isBusy,
                  keyboardType: TextInputType.phone,
                  inputFormatters: const [PhoneInputFormatter()],
                  textInputAction: TextInputAction.done,
                  autofillHints: const [
                    AutofillHints.telephoneNumber,
                  ],
                  autocorrect: false,
                  cursorColor: AppColors.primary,
                  style: AppText.medium_19a.copyWith(
                    color: AppColors.white,
                  ),
                  onChanged: (value) {
                    setState(() {
                      _phone = value;

                      if (_isCodeSent &&
                          _sentPhone != _normalizedPhone) {
                        _sentPhone = null;
                        _completedCode = null;
                        _code = '';
                        _otpVersion++;
                      }
                    });
                  },
                  onSubmitted: (_) => _sendCode(),
                  decoration: InputDecoration(
                    hintText: '+… …',
                    hintStyle: AppText.medium_18a.copyWith(
                      color: AppColors.whiteSecondary,
                    ),
                    prefixIcon: Icon(
                      Icons.phone_outlined,
                      color: AppColors.white,
                      size: 23,
                    ),
                    filled: true,
                    fillColor: AppColors.glass,
                    contentPadding: const EdgeInsets.symmetric(
                      horizontal: 18,
                      vertical: 18,
                    ),
                    border: OutlineInputBorder(
                      borderRadius: BorderRadius.circular(13),
                      borderSide: BorderSide(
                        color: AppColors.whiteSecondary,
                        width: 1.5,
                      ),
                    ),
                    enabledBorder: OutlineInputBorder(
                      borderRadius: BorderRadius.circular(13),
                      borderSide: BorderSide(
                        color: AppColors.whiteSecondary,
                        width: 1.5,
                      ),
                    ),
                    focusedBorder: OutlineInputBorder(
                      borderRadius: BorderRadius.circular(13),
                      borderSide: BorderSide(
                        color: AppColors.primary,
                        width: 2,
                      ),
                    ),
                    disabledBorder: OutlineInputBorder(
                      borderRadius: BorderRadius.circular(13),
                      borderSide: BorderSide(
                        color: AppColors.whiteSecondary,
                      ),
                    ),
                  ),
                ),

                const SizedBox(height: 15),

                // SEND CODE BUTTON

                AppAnimationButton(
                  colorHover: AppColors.glass,
                  colorPressed: AppColors.glass,
                  onPressed: _sendCode,
                  child: Opacity(
                    opacity: _isPhoneValid && !_isBusy ? 1 : 0.5,
                    child: Row(
                      mainAxisAlignment: MainAxisAlignment.center,
                      children: [
                        if (_isSending)
                          SizedBox(
                            width: 22,
                            height: 22,
                            child: CircularProgressIndicator(
                              strokeWidth: 2,
                              color: AppColors.white,
                            ),
                          )
                        else
                          Icon(
                            Icons.sms_outlined,
                            color: AppColors.white,
                            size: 25,
                          ),
                        const SizedBox(width: 10),
                        Flexible(
                          child: Text(
                            _isCodeSent
                                ? t.loginResendCode
                                : t.loginSendCode,
                            style: AppText.medium_19a.copyWith(
                              color: AppColors.white,
                            ),
                          ),
                        ),
                      ],
                    ),
                  ),
                ),

                const SizedBox(height: 20),

                // OTP DIVIDER

                Row(
                  children: [
                    Expanded(
                      child: Divider(
                        color: AppColors.whiteSecondary,
                        thickness: 1,
                      ),
                    ),
                    Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                      ),
                      child: Text(t.loginInputCode),
                    ),
                    Expanded(
                      child: Divider(
                        color: AppColors.whiteSecondary,
                        thickness: 1,
                      ),
                    ),
                  ],
                ),

                const SizedBox(height: 20),

                // OTP INPUT

                IgnorePointer(
                  ignoring: !_isCodeSent || _isBusy,
                  child: Opacity(
                    opacity: _isCodeSent ? 1 : 0.5,
                    child: OtpCodeInput(
                      key: ValueKey(_otpVersion),
                      width: isMore460 ? 65 : 55,
                      padding: isMore460 ? 16 : 12,
                      height: isMore460 ? 90 : 85,
                      borderColor: _isVerifying
                          ? AppColors.primary
                          : AppColors.white,
                      focusedBorderColor: AppColors.primary,
                      onChanged: (value) {
                        setState(() {
                          _code = value;

                          if (_completedCode != value) {
                            _completedCode = null;
                          }
                        });
                      },
                      onCompleted: (value) {
                        setState(() {
                          _code = value;
                          _completedCode = value;
                        });
                      },
                    ),
                  ),
                ),

                // CONFIRM BUTTON

                AppAnimationButton(
                  color: AppColors.primary,
                  colorBg: AppColors.black.withValues(alpha: 0.01),
                  colorHover: AppColors.black.withValues(alpha: 0.04),
                  colorPressed: AppColors.black.withValues(alpha: 0.1),
                  borderSide: 2,
                  borderSideActive: 2.5,
                  onPressed: _verifyCode,
                  child: Opacity(
                    opacity: _canVerify || _isVerifying ? 1 : 0.5,
                    child: Row(
                      mainAxisAlignment: MainAxisAlignment.center,
                      children: [
                        if (_isVerifying) ...[
                          SizedBox(
                            width: 20,
                            height: 20,
                            child: CircularProgressIndicator(
                              strokeWidth: 2,
                              color: AppColors.primary,
                            ),
                          ),
                          const SizedBox(width: 10),
                        ],
                        Text(
                          t.loginConfirm,
                          style: AppText.medium_18a.copyWith(
                            color: AppColors.primary,
                          ),
                        ),
                      ],
                    ),
                  ),
                ),

                const SizedBox(height: 40),

                // OTHER LOGIN METHODS

                Row(
                  children: [
                    Expanded(
                      child: Divider(
                        color: AppColors.whiteSecondary.withValues(
                          alpha: 0.7,
                        ),
                        thickness: 1,
                      ),
                    ),
                    Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                      ),
                      child: Text(
                        t.logiWithHelp,
                        style: AppText.light_14a.copyWith(
                          color: AppColors.white.withValues(alpha: 0.8),
                        ),
                      ),
                    ),
                    Expanded(
                      child: Divider(
                        color: AppColors.whiteSecondary.withValues(
                          alpha: 0.7,
                        ),
                        thickness: 1,
                      ),
                    ),
                  ],
                ),

                const SizedBox(height: 20),

                Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    // TELEGRAM

                    AppAnimationButton(
                      color: AppColors.transparent,
                      onPressed: () {
                        context.go('/login/telegram');
                      },
                      horizontal: 0,
                      vertical: 0,
                      borderSide: 0,
                      borderSideActive: 0,
                      colorBg: const Color(0xFF229ED9),
                      borderRadius: 13,
                      child: SizedBox(
                        width: 40,
                        height: 40,
                        child: Icon(
                          Icons.telegram,
                          color: AppColors.white,
                          size: 32,
                        ),
                      ),
                    ),

                    const SizedBox(width: 15),

                    // QR

                    AppAnimationButton(
                      color: AppColors.transparent,
                      onPressed: () {
                        context.go('/login/qr');
                      },
                      horizontal: 0,
                      vertical: 0,
                      borderSide: 0,
                      borderSideActive: 0,
                      colorBg: AppColors.white.withValues(alpha: 0.8),
                      colorHover: AppColors.white,
                      colorPressed: AppColors.whiteSecondary,
                      borderRadius: 13,
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(13),
                        child: SvgPicture.asset(
                          'assets/img/logo/qr.svg',
                          width: 40,
                          height: 40,
                          fit: BoxFit.cover,
                        ),
                      ),
                    ),

                    const SizedBox(width: 15),

                    // YANDEX

                    AppAnimationButton(
                      color: AppColors.transparent,
                      onPressed: _loginYandex,
                      horizontal: 0,
                      vertical: 0,
                      borderSide: 0,
                      borderSideActive: 0,
                      colorBg: AppColors.transparent,
                      borderRadius: 13,
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(13),
                        child: AvifImage.asset(
                          'assets/img/logo/yandex.avif',
                          width: 40,
                          height: 40,
                          fit: BoxFit.cover,
                        ),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
