import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:frontend/core/api/api_config.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/router/safe_go.dart';
import 'package:frontend/core/router/url_launcher.dart';
import 'package:frontend/core/security/device_id.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/features/login/widgets/code_boxes.dart';
import 'package:frontend/core/widgets/glass_widget.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:flutter_svg/flutter_svg.dart';

class LoginTelegram extends StatefulWidget {
  const LoginTelegram({super.key});

  @override
  State<LoginTelegram> createState() => _LoginTelegram();
}

class _LoginTelegram extends State<LoginTelegram> {
  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    final width = MediaQuery.sizeOf(context).width;
    final isMore460 = width >= 460;
    final isMore600 = width >= 600;

    return Center(
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          GlassWidget(
            blur: isMore600 ? 6 : 10,
            padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 30),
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
                      onPressed: () {},
                      horizontal: 0,
                      vertical: 0,
                      borderSide: 0,
                      borderSideActive: 0,
                      colorBg: AppColors.transparent,
                      borderRadius: 18,
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(18),
                        child: Image.asset(
                          'assets/img/logo/google.webp',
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
                        safeGo(context, 'LoginQr');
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
    );
  }
}
