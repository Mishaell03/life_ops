import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/router/safe_go.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/core/widgets/blur_widget.dart';
import 'package:frontend/core/widgets/qr_code.dart';
import 'package:frontend/core/widgets/tilt_card.dart';
import 'package:frontend/features/login/services/qr_login.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:universal_io/io.dart';

class LoginQr extends StatefulWidget {
  const LoginQr({super.key});

  @override
  State<LoginQr> createState() => _LoginQr();
}

class _LoginQr extends State<LoginQr> {
  bool _isSendingCode = false;
  String _code = '';
  int _expiresIn = 0;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _uploadingCode();
    });
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _uploadingCode() async {
    if (_isSendingCode) return;
    _timer?.cancel();

    setState(() {
      _isSendingCode = true;
    });

    try {
      final request = await QrLoginService.createCode(
        language: Localizations.localeOf(context).languageCode,
      );

      if (!mounted) return;

      setState(() {
        _code = request.code;
        _expiresIn = request.expiresIn;
      });

      _startTimer();
    } on AppException catch (e) {
      if (!mounted) return;

      AppNotice.error(context, message: e.code.localizedMessage(context));
    } on ApiException catch (e) {
      if (!mounted) return;
      final t = AppLocalizations.of(context)!;

      AppNotice.error(
        context,
        title: e.backendCode != null ? '${t.error}: ${e.backendCode}' : t.error,
        message: e.message,
      );
    } finally {
      if (mounted) {
        setState(() {
          _isSendingCode = false;
        });
      }
    }
  }

  void _startTimer() {
    _timer?.cancel();

    if (_expiresIn <= 0) return;

    _timer = Timer.periodic(const Duration(seconds: 1), ((timer) {
      if (!mounted) {
        timer.cancel();
        return;
      }

      if (_expiresIn <= 1) {
        timer.cancel();

        setState(() {
          _expiresIn = 0;
        });

        return;
      }

      setState(() {
        _expiresIn--;
      });
    }));
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    return Center(
      child: Column(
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
                t.loginScanQr,
                textAlign: TextAlign.center,
                style: AppText.medium_18a,
              ),
              const SizedBox(height: 15),
              (_isSendingCode || _code.isEmpty || _expiresIn <= 0)
                  ? BlurWidget(
                      width: 300,
                      height: 300,
                      child: IconButton(
                        onPressed: () {
                          _uploadingCode();
                        },
                        icon: Icon(Icons.update),
                      ),
                    )
                  : TiltCard(
                      width: 300,
                      height: null,
                      angle: (Platform.isIOS || Platform.isAndroid || kIsWeb)
                          ? 10
                          : 30,
                      child: AppQrService.widget(
                        bgColor: AppColors.black.withValues(alpha: 0.15),
                        data: 'lifeops.pipipopi.ru/login?${_code}',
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
        ],
      ),
    );
  }
}
