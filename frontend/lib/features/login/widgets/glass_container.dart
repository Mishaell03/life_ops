import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/router/url_launcher.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/features/login/widgets/code_boxes.dart';
import 'package:frontend/core/widgets/glass_widget.dart';
import 'package:frontend/l10n/app_localizations.dart';

class LoginGlass extends StatefulWidget {
  const LoginGlass({super.key});

  @override
  State<LoginGlass> createState() => _LoginGlass();
}

class _LoginGlass extends State<LoginGlass> {
  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    final width = MediaQuery.sizeOf(context).width;
    final isMore460 = width >= 460;
    final isMore600 = width >= 600;

    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            GlassWidget(
              blur: isMore600 ? 6 : 10,
              padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 24),
              width: isMore600 ? 450 : double.infinity,
              child: Column(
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
                        child: Text('ID', style: AppText.bold_19),
                      ),
                    ],
                  ),
                  const SizedBox(height: 35),
                  Text(
                    t.loginWelcomeTelegramText,
                    style: AppText.medium_18a.copyWith(color: AppColors.white),
                  ),
                  const SizedBox(height: 20),
                  AppAnimationButton(
                    onPressed: () async {
                      try {
                        final id = await DeviceIdService.createDeviceId();
                        final isOpened = await UrlLauncher.openExternalUrl(
                          ApiConfig.bot + id,
                        );

                        if (!isOpened && context.mounted) {
                          AppNotice.error(
                            context,
                            message: '${t.urlLauncherOpenError} Telegram',
                          );
                        }
                      } catch (e) {
                        if (!context.mounted) return;

                        AppNotice.error(
                          context,
                          message: t.errorTryLater,
                        );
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
                    width: isMore460 ? 55 : 45,
                    padding: isMore460 ? 13 : 10,
                    height: isMore460 ? 80 : 70,
                    borderColor: AppColors.white,
                    focusedBorderColor: AppColors.primary,
                  ),
                  AppAnimationButton(
                    color: AppColors.primary,
                    colorBg: AppColors.black.withValues(alpha: 0.01),
                    colorHover: AppColors.black.withValues(alpha: 0.04),
                    colorPressed: AppColors.black.withValues(alpha: 0.1),
                    borderSide: 2,
                    borderSideActive: 2.5,
                    onPressed: () {},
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
                  const SizedBox(height: 30),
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
                          color: AppColors.whiteSecondary.withValues(
                            alpha: 0.7,
                          ),
                          thickness: 1,
                        ),
                      ),
                    ],
                  ),
                  SizedBox(height: 10),
                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      AppAnimationButton(
                        color: AppColors.transparent,
                        onPressed: () {
                          AppNotice.error(context, message: 'Какой-то успех');
                        },
                        horizontal: 0,
                        vertical: 0,
                        borderSide: 0,
                        borderSideActive: 0,
                        colorBg: AppColors.transparent,
                        borderRadius: 13,
                        child: ClipRRect(
                          borderRadius: BorderRadius.circular(13),
                          child: AvifImage.asset(
                            'assets/img/logo/vk.avif',
                            width: 40,
                            height: 40,
                            fit: BoxFit.cover,
                          ),
                        ),
                      ),
                      const SizedBox(width: 10),
                      AppAnimationButton(
                        color: AppColors.transparent,
                        onPressed: () {},
                        horizontal: 0,
                        vertical: 0,
                        borderSide: 0,
                        borderSideActive: 0,
                        colorBg: AppColors.transparent,
                        borderRadius: 13,
                        child: ClipRRect(
                          borderRadius: BorderRadius.circular(13),
                          child: AvifImage.asset(
                            'assets/img/logo/gmail.avif',
                            width: 50,
                            height: 50,
                            fit: BoxFit.cover,
                          ),
                        ),
                      ),
                      const SizedBox(width: 10),
                      AppAnimationButton(
                        color: AppColors.transparent,
                        onPressed: () {},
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
            ),
          ],
        ),
      ),
    );
  }
}
