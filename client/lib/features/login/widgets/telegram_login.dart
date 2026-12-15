import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/router/url_launcher.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/features/login/services/telegram_login.dart';
import 'package:frontend/features/login/services/yandex_login.dart';
import 'package:frontend/features/login/widgets/code_boxes.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:flutter_svg/flutter_svg.dart';
import 'package:go_router/go_router.dart';

class LoginTelegram extends StatefulWidget {
  const LoginTelegram({super.key, this.yandexCallback});

  final Uri? yandexCallback;

  @override
  State<LoginTelegram> createState() => _LoginTelegram();
}

class _LoginTelegram extends State<LoginTelegram> {
  String _code = "";
  bool _isSending = false;
  Uri? _handledYandexCallback;

  @override
  void initState() {
    super.initState();
    if (widget.yandexCallback != null) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _completeYandex();
      });
    }
  }

  @override
  void didUpdateWidget(covariant LoginTelegram oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.yandexCallback != null &&
        widget.yandexCallback != oldWidget.yandexCallback) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _completeYandex();
      });
    }
  }

  Future<void> _completeYandex() async {
    final callback = widget.yandexCallback;
    if (_isSending || callback == null || callback == _handledYandexCallback) return;
    _handledYandexCallback = callback;
    setState(() { _isSending = true; });
    try {
      final response = await YandexLoginService.callback(callback);
      if (!mounted) return;
      context.goNamed(response.isNewAccount ? 'CreateRecoveryKey' : 'RestoreRecoveryKey');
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

  Future<void> _loginYandex() async {
    if (_isSending) return;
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
      if (mounted) {
        setState(() { _isSending = false; });
        if (widget.yandexCallback != null) await _completeYandex();
      }
    }
  }

  Future<void> _sendCode() async {
    if (_isSending) return;
    final t = AppLocalizations.of(context)!;

    setState(() {
      _isSending = true;
    });

    try {
      final response = await TelegramLoginFlowService.sendCode(
        code: _code,
        language: Localizations.localeOf(context).languageCode,
      );

      if (!mounted) return;

      if (response.isNewAccount) {
        // создает пароль
        context.goNamed('CreateRecoveryKey');
      } else {
        context.goNamed('RestoreRecoveryKey');
      }
    } on ApiException catch (e) {
      if (!mounted) return;

      AppNotice.error(
        context,
        title: (e.backendCode != null)
            ? '${t.error}: ${e.backendCode}'
            : t.error,
        message: e.message,
      );
    } catch (e) {
      if (!mounted) return;
      AppNotice.error(context, message: t.errorTryLater);
    } finally {
      if (mounted) {
        setState(() {
          _isSending = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    final width = MediaQuery.sizeOf(context).width;
    final isMore460 = width >= 460;

    return Center(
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
                      color: AppColors.whiteSecondary.withValues(alpha: 0.4),
                      borderRadius: BorderRadius.circular(10),
                    ),
                    alignment: Alignment.center,
                    height: 33,
                    width: 33,
                    child: Text('ID', style: AppText.bold_19),
                  ),
                ],
              ),
              const SizedBox(height: 25),
              Text(
                t.loginWelcomeTelegramText,
                textAlign: TextAlign.center,
                style: AppText.medium_18a.copyWith(color: AppColors.white),
              ),
              const SizedBox(height: 20),
              AppAnimationButton(
                colorHover: AppColors.glass,
                colorPressed: AppColors.glass,
                onPressed: () async {
                  try {
                    final isOpened = await UrlLauncher.openExternalUrl(
                      await TelegramLoginService.botUrl(),
                    );

                    if (!isOpened && context.mounted) {
                      AppNotice.error(
                        context,
                        message: '${t.errorUrlLauncherOpen} Telegram',
                      );
                    }
                  } catch (e) {
                    if (!context.mounted) return;

                    AppNotice.error(context, message: t.errorTryLater);
                  }
                },
                child: Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    Icon(Icons.telegram, color: AppColors.white, size: 28),
                    const SizedBox(width: 10),
                    Flexible(
                      child: Text(
                        t.loginWithTelegram,
                        style: AppText.medium_19a.copyWith(
                          color: AppColors.white,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 20),
              Row(
                children: [
                  Expanded(
                    child: Divider(
                      color: AppColors.whiteSecondary,
                      thickness: 1,
                    ),
                  ),
                  Padding(
                    padding: EdgeInsets.symmetric(horizontal: 10),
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
              OtpCodeInput(
                width: isMore460 ? 65 : 55,
                padding: isMore460 ? 16 : 12,
                height: isMore460 ? 90 : 85,
                borderColor: _isSending ? AppColors.primary : AppColors.white,
                focusedBorderColor: AppColors.primary,
                onChanged: (value) {
                  setState(() {
                    _code = value;
                  });
                },
                onCompleted: (value) {
                  setState(() {
                    _code = value;
                  });
                },
              ),

              AppAnimationButton(
                color: AppColors.primary,
                colorBg: AppColors.black.withValues(alpha: 0.01),
                colorHover: AppColors.black.withValues(alpha: 0.04),
                colorPressed: AppColors.black.withValues(alpha: 0.1),
                borderSide: 2,
                borderSideActive: 2.5,
                onPressed: _sendCode,
                child: Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    const SizedBox(width: 10),
                    Text(
                      t.loginConfirm,
                      style: AppText.medium_18a.copyWith(
                        color: AppColors.primary,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 40),
              Row(
                children: [
                  Expanded(
                    child: Divider(
                      color: AppColors.whiteSecondary.withValues(alpha: 0.7),
                      thickness: 1,
                    ),
                  ),
                  Padding(
                    padding: EdgeInsets.symmetric(horizontal: 10),
                    child: Text(
                      t.logiWithHelp,
                      style: AppText.light_14a.copyWith(
                        color: AppColors.white.withValues(alpha: 0.8),
                      ),
                    ),
                  ),
                  Expanded(
                    child: Divider(
                      color: AppColors.whiteSecondary.withValues(alpha: 0.7),
                      thickness: 1,
                    ),
                  ),
                ],
              ),
              SizedBox(height: 20),
              Row(
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  AppAnimationButton(
                    color: AppColors.transparent,
                    onPressed: () { context.go('/login/phone'); },
                    horizontal: 0,
                    vertical: 0,
                    borderSide: 0,
                    borderSideActive: 0,
                    colorBg: AppColors.transparent,
                    borderRadius: 13,
                    child: ClipRRect(
                      borderRadius: BorderRadius.circular(13),
                      child: Image.asset(
                        'assets/img/logo/phone.png',
                        width: 40,
                        height: 40,
                        fit: BoxFit.cover,
                      ),
                    ),
                  ),
                  const SizedBox(width: 15),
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
    );
  }
}
