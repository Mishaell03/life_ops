import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/router/safe_go.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/core/widgets/qr_code.dart';
import 'package:frontend/core/widgets/glass_widget.dart';
import 'package:frontend/core/widgets/tiltCard.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:universal_io/io.dart';

class LoginQr extends StatefulWidget {
  const LoginQr({super.key});

  @override
  State<LoginQr> createState() => _LoginQr();
}

class _LoginQr extends State<LoginQr> {
  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    final width = MediaQuery.sizeOf(context).width;
    final isMore450 = width >= 450;
    final isMore600 = width >= 600;

    return Center(
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          GlassWidget(
            blur: isMore600 ? 6 : 10,
            padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 30),
            width: isMore450 ? 400 : double.infinity,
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
                SizedBox(
                  width: 300,
                  child: Padding(
                    padding: EdgeInsets.symmetric(horizontal: 24),
                    child: Text(t.loginScanQr, textAlign: TextAlign.center),
                  ),
                ),
                const SizedBox(height: 15),
                FlutterTiltHoloCard(
                  width: 300,
                  height: null,
                  angle: (Platform.isIOS || Platform.isAndroid || kIsWeb) ? 10 : 30,
                  child: AppQrService.widget(
                    bgColor: AppColors.black.withValues(alpha: 0.15),
                    data: 'lifeops.nebinance.ru/login?123456789',
                    centerType: AppQrType.widget,
                    centerSize: 40,
                    centerBgColor: AppColors.transparent,
                    centerWidget: ClipRRect(
                      borderRadius: BorderRadius.circular(6),
                      child: Image.asset(
                        'assets/img/logo/icon.png',
                        width: 15,
                        height: 15,
                        fit: BoxFit.cover,
                      ),
                    ),
                  ),
                ),
                const SizedBox(height: 40),
                SizedBox(
                  width: 300,
                  child: AppAnimationButton(
                    colorPressed: AppColors.glass,
                    color: AppColors.whiteSecondary.withValues(alpha: 0.4),
                    horizontal: 10,
                    colorHover: AppColors.glass,
                    onPressed: () {
                      safeGo(context, 'LoginTelegram');
                    },
                    colorBg: AppColors.glass,
                    child: Text(
                      t.loginAnotherMethod,
                      softWrap: false,
                      textAlign: TextAlign.center,
                    ),
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
