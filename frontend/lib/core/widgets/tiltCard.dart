import 'package:flutter/material.dart';
import 'package:flutter_tilt/flutter_tilt.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:gradient_borders/box_borders/gradient_box_border.dart';

class FlutterTiltHoloCard extends StatelessWidget {
  final double width;
  final double? height;
  final Color color;
  final Color borderColor;
  final Widget child;
  final double angle;
  final double borderRadius;

  const FlutterTiltHoloCard({
    super.key,
    this.width = 300,
    this.height,
    this.color = AppColors.transparent,
    this.borderColor = AppColors.accentLight,
    required this.child,
    this.angle = 10,
    this.borderRadius = 24,
  });

  @override
  Widget build(BuildContext context) {
    return Tilt(
      tiltConfig: TiltConfig(
        angle: angle,
        leaveCurve: Curves.easeInOutCubicEmphasized,
        leaveDuration: const Duration(milliseconds: 1000),
      ),
      child: TiltBaseContainer(
        lightConfig: const LightConfig(disable: true),
        shadowConfig: const ShadowBaseConfig(disable: true),
        borderRadius: BorderRadius.circular(borderRadius),
        child: SizedBox(
          width: width,
          height: height,
          child: DecoratedBox(
            decoration: BoxDecoration(
              color: color,
              borderRadius: BorderRadius.circular(borderRadius),
              border: GradientBoxBorder(
                gradient: LinearGradient(
                  begin: Alignment.topCenter,
                  end: Alignment.bottomCenter,
                  colors: [
                    borderColor,
                    borderColor.withValues(alpha: 0.2),
                    borderColor.withValues(alpha: 0.4),
                    borderColor.withValues(alpha: 0.7),
                  ],
                  stops: [0.1, 0.3, 0.8, 1],
                ),
              ),
            ),
            child: child,
          ),
        ),
      ),
    );
  }
}
