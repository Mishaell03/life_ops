import 'dart:async';

import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/widgets/blur_widget.dart';
import 'package:frontend/l10n/app_localizations.dart';

enum AppNoticeType { success, error }

class AppNotice {
  const AppNotice._();

  static OverlayEntry? _currentNotice;
  static Timer? _timer;

  static void show(
    BuildContext context, {
    required String message,
    required AppNoticeType type,
    String? title,
  }) {
    // поверх всего
    final overlay = Overlay.of(context, rootOverlay: true);
    _remove();

    final entry = OverlayEntry(
      builder: (_) {
        return _NoticeWidget(
          message: message,
          type: type,
          titleMessage: title,
          onClose: _remove,
        );
      },
    );

    // сохранение чтобы потом дропрнуть
    _currentNotice = entry;

    // на экран вывод
    overlay.insert(entry);

    // таймер
    _timer = Timer(const Duration(seconds: 7), _remove);
  }

  // обработка успеха
  static void success(
    BuildContext context, {
    required String message,
    String? title,
  }) {
    show(context, message: message, title: title, type: AppNoticeType.success);
  }

  // обработка ошибок
  static void error(
    BuildContext context, {
    required String message,
    String? title,
  }) {
    show(context, message: message, title: title, type: AppNoticeType.error);
  }

  // удаление сообщения
  static void _remove() {
    _timer?.cancel();
    _timer = null;
    _currentNotice?.remove();
    _currentNotice = null;
  }
}

class _NoticeWidget extends StatelessWidget {
  final String message;
  final AppNoticeType type;
  final VoidCallback onClose;
  final String? titleMessage;

  const _NoticeWidget({
    required this.message,
    required this.type,
    required this.onClose,
    this.titleMessage,
  });

  bool get isError => type == AppNoticeType.error;

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    final width = MediaQuery.sizeOf(context).width;
    final isMore600 = width >= 600;

    final Color color = isError ? AppColors.error : AppColors.primary;
    final Color colorText = AppColors.white.withValues(alpha: 0.9);

    final IconData icon = isError
        ? Icons.error_outline_outlined
        : Icons.check_circle_outline_outlined;
    final String title = isError ? t.error : t.success;

    return Positioned(
      left: 16,
      right: 16,
      bottom: 16,
      child: Align(
        alignment: Alignment.bottomCenter,
        child: ConstrainedBox(
          constraints: BoxConstraints(
            maxWidth: isMore600 ? 520 : double.infinity,
          ),
          // Material - для корректности окна
          child: Material(
            color: AppColors.transparent,
            child: BlurWidget(
              borderColor: color,
              bgColor: color.withValues(alpha: 0.2),
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
              radius: 18,
              accentColor: color,
              child: Row(
                children: [
                  Icon(icon, color: color, size: 26),
                  SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          titleMessage ?? title,
                          style: AppText.medium_18a.copyWith(
                            color: colorText,
                          ),
                        ),
                        SizedBox(height: 4),
                        Text(
                          message,
                          style: AppText.medium_14a.copyWith(
                            color: colorText,
                          ),
                          maxLines: 3,
                          overflow: TextOverflow.ellipsis,
                        ),
                      ],
                    ),
                  ),
                  SizedBox(width: 10),
                  IconButton(
                    onPressed: onClose,
                    mouseCursor: SystemMouseCursors.click,
                    icon: Icon(
                      Icons.close,
                      color: colorText,
                      size: 18,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
