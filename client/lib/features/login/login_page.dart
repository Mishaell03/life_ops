import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:frontend/core/components/scroll.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/widgets/glass/widgets/liquid_glass.dart';
import 'package:frontend/core/widgets/glass/widgets/liquid_glass_view.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_position.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_refresh_rate.dart';
import 'package:universal_io/io.dart';

class LoginPage extends StatelessWidget {
  final Widget child;

  const LoginPage({super.key, required this.child});

  @override
  Widget build(BuildContext context) {
    final size = MediaQuery.sizeOf(context);
    final padding = MediaQuery.paddingOf(context);

    final isMore450 = size.width >= 450;
    final isMore600 = size.height >= 600;

    const headerHeight = 40.0;
    final availableHeight = size.height - padding.top - headerHeight;
    final glassHeight = min(650.0, availableHeight - 20);

    final bool isMobile = Platform.isIOS || Platform.isAndroid;

    return Scaffold(
      body: LiquidGlassView(
        refreshRate: LiquidGlassRefreshRate.high,
        backgroundWidget: ColorFiltered(
          colorFilter: ColorFilter.mode(
            AppColors.black.withValues(alpha: 0.3),
            BlendMode.darken,
          ),
          child: Image.asset(
            Platform.isMacOS || Platform.isWindows || Platform.isLinux || kIsWeb
                ? 'assets/img/login.webp'
                : 'assets/img/img.webp',
            fit: BoxFit.cover,
          ),
        ),
        children: [
          LiquidGlass(
            diagonalFlip: 0.4,
            width: isMore450 ? 400 : size.width - 30,
            height: glassHeight,
            distortion: 0.2,
            distortionWidth: 80,

            position: LiquidGlassAlignPosition(
              alignment: (Platform.isIOS | Platform.isAndroid)
                  ? Alignment(0, headerHeight / (size.height - glassHeight))
                  : Alignment.center,
            ),

            child: AppVerticalScroll(
              paddingH: 20,
              paddingV: 0,
              scrollbar: false,
              overscroll: false,
              child: Padding(
                padding: EdgeInsets.only(
                  top: isMobile
                      ? 0
                      : isMore600
                      ? 50
                      : 30,
                  bottom: isMobile ? 0 : 30,
                ),
                child: child,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
