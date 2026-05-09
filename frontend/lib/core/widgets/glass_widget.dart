import 'dart:ui';
import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:gradient_borders/box_borders/gradient_box_border.dart';

class GlassWidget extends StatelessWidget {
  final Widget child;
  final EdgeInsetsGeometry margin;
  final EdgeInsetsGeometry padding;
  final Color accentColor;
  final Color borderColor;
  final Color? bgColor;
  final double radius;
  final double? width;
  final double? height;
  final double blur;

  const GlassWidget({
    super.key,
    required this.child,
    this.margin = EdgeInsets.zero,
    this.padding = const EdgeInsets.all(16),
    this.radius = 28,
    this.width,
    this.height,
    this.blur = 5,
    this.accentColor = AppColors.accent,
    this.bgColor,
    this.borderColor = AppColors.white,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      margin: margin,
      width: width,
      height: height,
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(radius),
        boxShadow: [
          BoxShadow(
            color: AppColors.black.withValues(alpha: 0.05),
            blurRadius: 30,
            offset: const Offset(0, 18),
          ),
          BoxShadow(
            color: bgColor ?? accentColor.withValues(alpha: 0.2),
            blurRadius: 50,
            offset: const Offset(0, 0),
          ),
        ],
      ),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(radius),
        child: Stack(
          children: [
            Padding(
              padding: const EdgeInsets.all(30),
              child: ClipRRect(
                borderRadius: BorderRadius.circular(radius - 1),
                child: BackdropFilter(
                  filter: ImageFilter.blur(sigmaX: blur, sigmaY: blur*2.5),
                  child: Container(
                    decoration: BoxDecoration(
                      boxShadow: [
                        BoxShadow(
                          color: AppColors.black.withValues(alpha: 0.1),
                          spreadRadius: 1,
                          blurRadius: 10,
                        ),
                        BoxShadow(
                          color: AppColors.white.withValues(alpha: 0.01),
                          spreadRadius: 1,
                          blurRadius: 10,
                        ),
                        BoxShadow(
                          color: accentColor.withValues(alpha: 0.01),
                          spreadRadius: 10,
                          blurRadius: 100,
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
            BackdropFilter(
              filter: ImageFilter.blur(sigmaX: blur + blur, sigmaY: blur),
              child: Container(
                decoration: BoxDecoration(
                  boxShadow: [
                    BoxShadow(
                      color: AppColors.whiteSecondary.withValues(alpha:0.02),
                      spreadRadius: 1,
                      blurRadius: 10,
                    ),
                  ],
                ),
              ),
            ),
            Padding(
              padding: padding / 2,
              child: Container(
                decoration: BoxDecoration(
                  borderRadius: BorderRadius.circular(radius),
                  boxShadow: [
                    BoxShadow(
                      color: Colors.black.withValues(alpha: 0.09),
                      blurRadius: 10,
                    ),
                  ],
                  gradient: LinearGradient(
                    begin: Alignment.topCenter,
                    end: Alignment.bottomCenter,
                    colors: [
                      AppColors.white.withValues(alpha: 0.01),
                      AppColors.black.withValues(alpha: 0.03),
                      AppColors.black.withValues(alpha: 0.04),
                      AppColors.black.withValues(alpha: 0.03),
                      AppColors.white.withValues(alpha: 0.01),
                    ],
                  ),
                ),
              ),
            ),
            Positioned.fill(
              child: Container(
                decoration: BoxDecoration(
                  borderRadius: BorderRadius.circular(radius),
                  border: GradientBoxBorder(
                    gradient: LinearGradient(
                      begin: Alignment.topLeft,
                      end: Alignment.bottomRight,
                      colors: [
                        borderColor,
                        borderColor.withValues(alpha: 0.2),
                        borderColor.withValues(alpha: 0.1),
                        borderColor.withValues(alpha: 0.5),
                        borderColor.withValues(alpha: 0.7),
                      ],
                      stops: [0.1, 0.3, 0.6, 0.8, 1],
                    ),
                  ),
                ),
              ),
            ),
            Padding(
              padding: padding,
              child: Center(child: child),
            ),
          ],
        ),
      ),
    );
  }
}
