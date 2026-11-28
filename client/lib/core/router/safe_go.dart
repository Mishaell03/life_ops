import 'package:flutter/cupertino.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:go_router/go_router.dart';

void safeGo(BuildContext context, String name, {String? errorMessage}) {
  final t = AppLocalizations.of(context)!;
  try {
    GoRouter.of(context).goNamed(name);
  } catch (e) {
    AppNotice.error(context, message: errorMessage ?? t.errorGoRouterOpen);
  }
}