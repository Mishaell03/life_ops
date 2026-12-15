import 'package:flutter/material.dart';
import 'package:frontend/core/api/models/recovery_key.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/app_exception.dart';
import 'package:frontend/core/errors/crypto.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/core/router/safe_go.dart';
import 'package:frontend/features/login/services/recovery_key.dart';
import 'package:frontend/l10n/app_localizations.dart';

enum RecoveryKeyMode { create, restore }

class RecoveryKey extends StatefulWidget {
  final RecoveryKeyMode mode;

  const RecoveryKey({super.key, required this.mode});

  @override
  State<RecoveryKey> createState() => _RecoveryKey();
}

class _RecoveryKey extends State<RecoveryKey> {
  String _key = "";
  bool _isSending = false;
  bool _isPasswordHidden = true;
  bool _isWarningAccepted = false;
  RecoveryKeyPayload? _payload;

  @override
  void initState() {
    super.initState();

    if (widget.mode == RecoveryKeyMode.restore) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) {
          _loadRecoveryPayload();
        }
      });
    }
  }

  // загрузка ключа если восстановление акаунта
  Future<void> _loadRecoveryPayload() async {
    setState(() {
      _isSending = true;
    });

    try {
      final payload = await RecoveryKeyFlowService.loadRecoveryPayload();

      if (!mounted) return;

      setState(() {
        _payload = payload;
      });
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
    } catch (_) {
      if (!mounted) return;

      AppNotice.error(
        context,
        message: AppLocalizations.of(context)!.errorTryLater,
      );
    } finally {
      if (mounted) {
        setState(() {
          _isSending = false;
        });
      }
    }
  }

  // отправка созданого ключа шифрования
  Future<void> _createRecoveryKey() async {
    if (_isSending) return;

    setState(() {
      _isSending = true;
    });

    try {
      await RecoveryKeyFlowService.createRecoveryKey(password: _key);

      if (!mounted) return;

      safeGo(context, 'Profile');
    } on AppException catch (e) {
      if (!mounted) return;

      AppNotice.error(context, message: e.code.localizedMessage(context));
    } on CryptoException catch (e) {
      if (!mounted) return;
      final t = AppLocalizations.of(context)!;
      AppNotice.error(
        context,
        title: '${t.error}: RECOVERY_CRYPTO_${e.code.name.toUpperCase()}',
        message: e.localizedMessage(context),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      final t = AppLocalizations.of(context)!;

      AppNotice.error(
        context,
        title: e.backendCode != null ? '${t.error}: ${e.backendCode}' : t.error,
        message: e.message,
      );
    } catch (_) {
      if (!context.mounted) return;

      AppNotice.error(
        context,
        message: AppLocalizations.of(context)!.errorTryLater,
      );
    } finally {
      if (mounted) {
        setState(() {
          _isSending = false;
        });
      }
    }
  }

  // востановление старого ключа шифрования по паролю
  Future<void> _loginInOldAccount() async {
    if (_isSending) return;
    if (_payload == null) return;
    setState(() {
      _isSending = true;
    });

    try {
      await RecoveryKeyFlowService.decryptRecoveryKey(
        payload: _payload!,
        password: _key,
      );

      if (!mounted) return;

      safeGo(context, 'Profile');
    } on AppException catch (e) {
      if (!context.mounted) return;

      AppNotice.error(context, message: e.code.localizedMessage(context));
    } on ApiException catch (e) {
      if (!mounted) return;

      AppNotice.error(
        context,
        title: '${AppLocalizations.of(context)!.error}: ${e.backendCode}',
        message: e.message,
      );
    } catch (_) {
      if (!mounted) return;

      AppNotice.error(
        context,
        message: AppLocalizations.of(context)!.errorTryLater,
      );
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
    final isCreate = widget.mode == RecoveryKeyMode.create;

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
                isCreate ? t.recoveryKeyCreate : t.recoveryKeyRestore,
                textAlign: TextAlign.center,
                style: AppText.medium_15a.copyWith(color: AppColors.white),
              ),
              const SizedBox(height: 25),
              TextField(
                obscureText: _isPasswordHidden,
                onChanged: (value) {
                  _key = value;
                },
                decoration: InputDecoration(
                  labelText: t.recoveryKeyInput,
                  labelStyle: AppText.medium_18a,

                  filled: true,
                  fillColor: AppColors.glass,

                  enabledBorder: OutlineInputBorder(
                    borderRadius: BorderRadius.circular(15),
                    borderSide: BorderSide(color: AppColors.glass),
                  ),

                  focusedBorder: OutlineInputBorder(
                    borderRadius: BorderRadius.circular(15),
                    borderSide: BorderSide(color: AppColors.primary),
                  ),

                  suffixIcon: Container(
                    width: 56,
                    decoration: BoxDecoration(
                      border: Border(
                        left: BorderSide(
                          color: AppColors.white.withValues(alpha: 0.2),
                          width: 2,
                        ),
                      ),
                    ),
                    child: AppAnimationButton(
                      colorHover: AppColors.transparent,
                      color: AppColors.transparent,
                      onPressed: () {
                        setState(() {
                          _isPasswordHidden = !_isPasswordHidden;
                        });
                      },
                      child: Icon(
                        _isPasswordHidden
                            ? Icons.visibility_outlined
                            : Icons.visibility_off_outlined,
                        color: AppColors.white,
                        size: 20,
                      ),
                    ),
                  ),
                ),
              ),
              const SizedBox(height: 30),
              if (isCreate)
                Column(
                  children: [
                    _RecoveryInfoCard(),
                    const SizedBox(height: 10),

                    SizedBox(
                      width: isMore460 ? 400 : width - 40,
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Checkbox(
                            value: _isWarningAccepted,
                            activeColor: AppColors.primary,
                            checkColor: AppColors.black,
                            shape: RoundedRectangleBorder(
                              borderRadius: BorderRadius.circular(5),
                            ),
                            side: BorderSide(
                              color: AppColors.white.withValues(alpha: 0.7),
                            ),
                            hoverColor: AppColors.transparent,
                            focusColor: AppColors.transparent,
                            overlayColor: WidgetStateProperty.all(
                              AppColors.transparent,
                            ),
                            onChanged: (value) {
                              setState(() {
                                _isWarningAccepted = value ?? false;
                              });
                            },
                          ),
                          Expanded(
                            child: Padding(
                              padding: const EdgeInsets.only(top: 12),
                              child: Text(
                                t.recoveryKeyCheckBox,
                                style: isMore460
                                    ? (AppText.medium_15a.copyWith(
                                        color: AppColors.white.withValues(
                                          alpha: 0.9,
                                        ),
                                      ))
                                    : (AppText.medium_12a.copyWith(
                                        color: AppColors.white.withValues(
                                          alpha: 0.9,
                                        ),
                                      )),
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
              const SizedBox(height: 20),
              _AnimationButton(
                color: isCreate
                    ? (!_isWarningAccepted
                          ? AppColors.primary.withValues(alpha: 0.5)
                          : AppColors.primary)
                    : AppColors.primary,
                onPressed: isCreate
                    ? (!_isWarningAccepted ? null : _createRecoveryKey)
                    : _loginInOldAccount,
                text: t.loginConfirm,
              ),

              if (!isCreate)
                Column(
                  children: [
                    SizedBox(height: 20),
                    _AnimationButton(
                      color: AppColors.white.withValues(alpha: 0.7),
                      // TODO: редирект на страницу с возможными вариантамии для входа
                      onPressed: null,
                      text: t.loginAnotherMethod,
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

class _RecoveryInfoCard extends StatelessWidget {
  const _RecoveryInfoCard();

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    return Container(
      width: double.infinity,
      padding: const EdgeInsets.fromLTRB(16, 15, 16, 15),
      decoration: BoxDecoration(
        color: AppColors.black.withValues(alpha: 0.24),
        borderRadius: BorderRadius.circular(22),
        border: Border.all(
          color: AppColors.primary.withValues(alpha: 0.6),
          width: 1.2,
        ),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Container(
            width: 36,
            height: 36,
            alignment: Alignment.center,
            decoration: BoxDecoration(
              color: AppColors.primary.withValues(alpha: 0.13),
              borderRadius: BorderRadius.circular(12),
              border: Border.all(
                color: AppColors.primary.withValues(alpha: 0.28),
                width: 1,
              ),
            ),
            child: Icon(
              Icons.shield_outlined,
              color: AppColors.primary,
              size: 21,
            ),
          ),

          const SizedBox(width: 13),

          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  t.recoveryKey,
                  style: AppText.medium_18a.copyWith(color: AppColors.white),
                ),

                const SizedBox(height: 6),

                Text(
                  t.recoveryKeySaveInSecureStorage,
                  style: AppText.medium_12a.copyWith(
                    color: AppColors.white.withValues(alpha: 0.7),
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

class _AnimationButton extends StatelessWidget {
  final Color color;
  final String text;
  final VoidCallback? onPressed;

  const _AnimationButton({
    required this.color,
    required this.text,
    this.onPressed,
  });

  @override
  Widget build(BuildContext context) {
    return AppAnimationButton(
      color: color,
      colorBg: AppColors.black.withValues(alpha: 0.01),
      colorHover: AppColors.black.withValues(alpha: 0.04),
      colorPressed: AppColors.black.withValues(alpha: 0.1),
      borderSide: 2,
      borderSideActive: 2.5,
      onPressed: onPressed,
      child: Row(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          const SizedBox(width: 10),
          Text(text, style: AppText.medium_18a.copyWith(color: color)),
        ],
      ),
    );
  }
}
