import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/router/safe_go.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/features/profile/services/profile.dart';
import 'package:frontend/l10n/app_localizations.dart';

class ProfilePage extends StatefulWidget {
  const ProfilePage({super.key});

  @override
  State<ProfilePage> createState() => _ProfilePage();
}

class _ProfilePage extends State<ProfilePage> {
  UserProfile? _profile;
  bool _loading = true;
  bool _sending = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      final profile = await ProfileService.load();
      if (mounted) setState(() => _profile = profile);
    } catch (e) {
      if (!mounted) return;
      _error(e);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  void _error(Object error) {
    final t = AppLocalizations.of(context)!;
    AppNotice.error(
      context,
      title: error is ApiException && error.backendCode != null
          ? '${t.error}: ${error.backendCode}'
          : t.error,
      message: t.errorTryLater,
    );
  }

  Future<void> _logout() async {
    if (_sending) return;
    setState(() => _sending = true);
    try {
      await ProfileService.logout();
      if (mounted) safeGo(context, 'LoginTelegram');
    } catch (e) {
      if (mounted) _error(e);
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    final profile = _profile;
    return Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(t.profileTitle, style: AppText.medium_18a, textAlign: TextAlign.center),
        const SizedBox(height: 20),
        if (_loading)
          const Center(child: CircularProgressIndicator())
        else if (profile != null) ...[
          Text('${t.profileName}: ${profile.name ?? '—'}'),
          const SizedBox(height: 10),
          Text('${t.profilePhone}: ${profile.phone ?? '—'}'),
          if (profile.email != null) ...[
            const SizedBox(height: 10),
            Text('${t.profileEmail}: ${profile.email}'),
          ],
        ] else
          TextButton(onPressed: _load, child: Text(t.profileRetry)),
        const SizedBox(height: 25),
        if (_sending)
          const Center(child: CircularProgressIndicator())
        else ...[
          AppAnimationButton(
            onPressed: () => safeGo(context, 'ProfileQr'),
            child: Text(t.qrScan),
          ),
          const SizedBox(height: 15),
          TextButton(onPressed: _logout, child: Text(t.profileLogout)),
        ],
      ],
    );
  }
}
