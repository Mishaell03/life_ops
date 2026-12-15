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
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:universal_io/io.dart';

class LoginQr extends StatefulWidget {
  const LoginQr({super.key});

  @override
  State<LoginQr> createState() => _LoginQr();
}

class _LoginQr extends State<LoginQr> with WidgetsBindingObserver {
  bool _isSendingCode = false;
  String _code = '';
  int _expiresIn = 0;
  Timer? _timer;
  QrLoginService? _attempt;
  QrChallenge? _challenge;
  bool _connected = false;
  bool _busy = false;
  bool _foreground = true;
  bool _suppressError = false;
  bool _legacySessionBlocked = false;
  bool _resettingLegacy = false;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _uploadingCode();
    });
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _timer?.cancel();
    unawaited(_attempt?.close());
    super.dispose();
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    _foreground = state == AppLifecycleState.resumed;
    if (state == AppLifecycleState.paused ||
        state == AppLifecycleState.hidden ||
        state == AppLifecycleState.detached) {
      // Leaving the foreground invalidates this challenge; resume manually with
      // a fresh socket instead of silently reusing the old code.
      _suppressError = true;
      unawaited(_attempt?.close());
    }
  }

  Future<void> _uploadingCode() async {
    if (!mounted || !_foreground || _busy || _connected || _resettingLegacy) {
      return;
    }
    _suppressError = false;
    _busy = true;
    _timer?.cancel();

    setState(() {
      _isSendingCode = true;
      _code = '';
      _expiresIn = 0;
    });

    try {
      if (await QrSessionStore.read() != null) {
        if (mounted) setState(() => _connected = true);
        return;
      }
      await _attempt?.close();
      if (!mounted || !_foreground) return;
      final attempt = _attempt = QrLoginService();
      await attempt.login(
        language: Localizations.localeOf(context).languageCode,
        onChallenge: (challenge) {
          if (!mounted) return;
          setState(() {
            _challenge = challenge;
            _code = challenge.code;
            _expiresIn = challenge.expiresIn;
            _isSendingCode = false;
          });
          _startTimer();
        },
      );

      if (!mounted) return;

      setState(() {
        _connected = true;
        _code = '';
        _expiresIn = 0;
      });
    } on AppException catch (e) {
      if (!mounted || _suppressError) return;

      AppNotice.error(context, message: e.code.localizedMessage(context));
    } on ApiException catch (e) {
      if (!mounted || _suppressError) return;
      setState(
        () => _legacySessionBlocked = e.backendCode == 'QR_SESSION_EXISTS',
      );
      final t = AppLocalizations.of(context)!;

      AppNotice.error(
        context,
        title: e.backendCode != null ? '${t.error}: ${e.backendCode}' : t.error,
        message: t.qrFailed,
      );
    } catch (_) {
      if (mounted && !_suppressError) {
        AppNotice.error(
          context,
          message: AppLocalizations.of(context)!.qrFailed,
        );
      }
    } finally {
      _timer?.cancel();
      _busy = false;
      if (mounted) {
        setState(() {
          _isSendingCode = false;
          _expiresIn = 0;
          _code = '';
        });
      }
    }
  }

  Future<void> _resetLegacySession() async {
    if (_busy || _resettingLegacy || !_legacySessionBlocked) return;
    setState(() => _resettingLegacy = true);
    var restart = false;
    final t = AppLocalizations.of(context)!;
    try {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (dialogContext) => AlertDialog(
          title: Text(t.qrResetLegacy),
          content: Text(t.qrResetLegacyWarning),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: Text(t.qrCancel),
            ),
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(true),
              child: Text(t.loginConfirm),
            ),
          ],
        ),
      );
      if (confirmed != true || !mounted) return;
      await _attempt?.close();
      if (!mounted) return;
      await QrSessionStore.clearLegacySession();
      if (!mounted) return;
      setState(() => _legacySessionBlocked = false);
      restart = true;
    } catch (_) {
      if (mounted) AppNotice.error(context, message: t.qrFailed);
    } finally {
      if (mounted) setState(() => _resettingLegacy = false);
    }
    if (restart && mounted) await _uploadingCode();
  }

  void _startTimer() {
    _timer?.cancel();

    if (_expiresIn <= 0) return;

    _timer = Timer.periodic(const Duration(seconds: 1), ((timer) {
      if (!mounted) {
        timer.cancel();
        return;
      }

      final remaining = _challenge?.expiresIn ?? 0;
      if (remaining <= 0) {
        timer.cancel();
        unawaited(_attempt?.close());

        setState(() {
          _expiresIn = 0;
        });

        return;
      }

      setState(() {
        _expiresIn = remaining;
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
              if (_connected)
                Padding(
                  padding: const EdgeInsets.all(24),
                  child: Text(t.qrConnected, textAlign: TextAlign.center),
                )
              else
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
                          data: _code,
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
              if (!_connected && _expiresIn > 0)
                Text('${t.qrWaiting} · $_expiresIn'),
              if (_legacySessionBlocked)
                TextButton(
                  onPressed: _busy || _resettingLegacy
                      ? null
                      : _resetLegacySession,
                  child: Text(t.qrResetLegacy),
                ),
              const SizedBox(height: 15),
              TextButton.icon(
                onPressed: () async {
                  _suppressError = true;
                  await _attempt?.close();
                  if (context.mounted) safeGo(context, 'QrApprove');
                },
                icon: const Icon(Icons.qr_code_scanner),
                label: Text(t.qrScan),
              ),
              const SizedBox(height: 15),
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
