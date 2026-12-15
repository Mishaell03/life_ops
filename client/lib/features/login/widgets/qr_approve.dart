import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/errors/api_exception.dart';
import 'package:frontend/core/errors/notice.dart';
import 'package:frontend/core/security/crypto.dart';
import 'package:frontend/core/router/safe_go.dart';
import 'package:frontend/core/widgets/animation_button.dart';
import 'package:frontend/features/login/models/qr_login.dart';
import 'package:frontend/features/login/services/qr_login.dart';
import 'package:frontend/features/login/services/qr_session.dart';
import 'package:frontend/l10n/app_localizations.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

/// No approval is sent until the user sees the recipient and confirms it.
class QrApprovalPage extends StatefulWidget {
  final String returnRoute;

  const QrApprovalPage({super.key, this.returnRoute = 'LoginQr'});
  @override
  State<QrApprovalPage> createState() => _QrApprovalPageState();
}

class _QrApprovalPageState extends State<QrApprovalPage> {
  QrSession? _session;
  QrPayload? _payload;
  bool _loading = true;
  bool _sending = false;
  bool _approved = false;
  bool _failed = false;

  @override
  void initState() {
    super.initState();
    _loadSession();
  }

  Future<void> _loadSession() async {
    QrSession? session;
    try {
      session = await QrSessionStore.read();
      if (!await CryptoService.hasKey) session = null;
    } catch (_) {
      /* A missing/corrupt session cannot approve a transfer. */
      session = null;
    }
    if (mounted) {
      setState(() {
        _session = session;
        _loading = false;
      });
    }
  }

  void _scan(BarcodeCapture capture) {
    if (!mounted || _payload != null || _sending || _failed) return;
    for (final barcode in capture.barcodes) {
      final text = barcode.rawValue;
      if (text == null) continue;
      try {
        final payload = QrPayload.scan(text);
        setState(() => _payload = payload);
      } catch (_) {
        // Stop the camera after invalid input too; avoid repeated notices.
        setState(() => _failed = true);
        AppNotice.error(
          context,
          message: AppLocalizations.of(context)!.qrInvalid,
        );
      }
      return;
    }
  }

  Future<void> _approve() async {
    if (_sending || _payload == null || _session == null || _failed) return;
    setState(() => _sending = true);
    try {
      await QrApprovalService().approve(payload: _payload!, session: _session!);
      if (mounted) setState(() => _approved = true);
    } catch (error) {
      if (!mounted) return;
      setState(() => _failed = true);
      final t = AppLocalizations.of(context)!;
      AppNotice.error(
        context,
        message: t.qrFailed,
        title: error is ApiException && error.backendCode != null
            ? '${t.error}: ${error.backendCode}'
            : t.error,
      );
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    final cameraSupported =
        kIsWeb ||
        {
          TargetPlatform.android,
          TargetPlatform.iOS,
          TargetPlatform.macOS,
        }.contains(defaultTargetPlatform);
    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        Text(t.qrScan, style: AppText.medium_18a, textAlign: TextAlign.center),
        const SizedBox(height: 20),
        if (_loading)
          const CircularProgressIndicator()
        else if (_session == null)
          Text(t.qrSessionRequired)
        else if (_approved)
          Text(t.qrApproved)
        else if (_failed) ...[
          Text(t.qrFailed),
          TextButton(
            onPressed: () => setState(() {
              _failed = false;
              _payload = null;
            }),
            child: Text(t.qrRescan),
          ),
        ] else if (_payload case final payload?) ...[
          Text(t.qrWarning, textAlign: TextAlign.center),
          const SizedBox(height: 16),
          Text(t.qrNewDevice),
          SelectableText(payload.deviceId),
          const SizedBox(height: 10),
          Text(t.qrKeyBinding),
          SelectableText(payload.thumbprint, textAlign: TextAlign.center),
          const SizedBox(height: 20),
          if (_sending)
            const CircularProgressIndicator()
          else
            AppAnimationButton(onPressed: _approve, child: Text(t.qrConfirm)),
        ] else if (cameraSupported)
          SizedBox(
            height: 300,
            width: 300,
            child: MobileScanner(
              onDetect: _scan,
              errorBuilder: (context, error) => Center(child: Text(t.qrCamera)),
            ),
          )
        else
          Text(t.qrCamera),
        const SizedBox(height: 15),
        if (!_sending)
          TextButton(
            onPressed: () => safeGo(context, widget.returnRoute),
            child: Text(t.qrCancel),
          ),
      ],
    );
  }
}
