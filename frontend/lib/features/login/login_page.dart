import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:frontend/core/components/scroll.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/widgets/glass/widgets/liquid_glass.dart';
import 'package:frontend/core/widgets/glass/widgets/liquid_glass_view.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_position.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_refresh_rate.dart';

class LoginPage extends StatelessWidget {
  final Widget child;

  const LoginPage({super.key, required this.child});

  @override
  Widget build(BuildContext context) {
    final size = MediaQuery.sizeOf(context);
    final isMore450 = size.width >= 450;
    final isMore600 = size.width >= 600;

    final isMore650 = size.height >= 650;

    return Scaffold(
      body: LiquidGlassView(
        refreshRate: LiquidGlassRefreshRate.high,
        backgroundWidget: ColorFiltered(
          colorFilter: ColorFilter.mode(
            AppColors.black.withValues(alpha: 0.3),
            BlendMode.darken,
          ),
          child: AvifImage.asset('assets/img/login.avif', fit: BoxFit.cover),
        ),
        children: [
          LiquidGlass(
            diagonalFlip: 0.4,
            width: isMore450
                ? isMore600
                      ? 400
                      : 350
                : 320,
            height: isMore650 ? 650 : MediaQuery.of(context).size.height - 40,
            distortion: 0.2,
            distortionWidth: 60,
            position: LiquidGlassAlignPosition(alignment: Alignment.center),
            child: AppVerticalScroll(padding: 20, scrollbar: false, overscroll:false, child: child),
          ),
        ],
      ),
    );
  }
}
