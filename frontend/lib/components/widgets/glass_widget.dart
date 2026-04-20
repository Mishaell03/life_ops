import 'dart:ui';
import 'package:flutter/material.dart';
import 'package:frontend/components/theme.dart';

class GlassWidget extends StatelessWidget {
  final Widget child;
  final EdgeInsetsGeometry margin;
  final EdgeInsetsGeometry padding;
  final Color accentColor;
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
            color: Colors.black.withOpacity(0.04),
            blurRadius: 30,
            offset: const Offset(0, 18),
          ),
          // BoxShadow(
          //   color: AppColors.glass,
          //   blurRadius: 20,
          //   offset: const Offset(0, 18),
          // ),
          BoxShadow(
            color: accentColor.withOpacity(0.10),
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
              padding: const EdgeInsets.all(20),
              child: ClipRRect(
                borderRadius: BorderRadius.circular(radius - 1),
                child: BackdropFilter(
                  filter: ImageFilter.blur(sigmaX: blur, sigmaY: blur * 5),
                  child:
                      Container(
                        decoration: BoxDecoration(
                          boxShadow: [
                            BoxShadow(
                              color: AppColors.black.withOpacity(0.1),
                              spreadRadius: 1,
                              blurRadius: 10,
                            ),
                            BoxShadow(
                              color: accentColor.withOpacity(0.01),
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
              filter: ImageFilter.blur(sigmaX: blur - 1, sigmaY: blur - 1),
              child: Container(
                decoration: BoxDecoration(
                  boxShadow: [
                    BoxShadow(
                      color: AppColors.whiteSecondary.withOpacity(0.02),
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
                      color: Colors.black.withOpacity(0.09),
                      blurRadius: 10,
                    ),
                  ],
                  gradient: LinearGradient(
                    begin: Alignment.topCenter,
                    end: Alignment.bottomCenter,
                    colors: [
                      AppColors.white.withOpacity(0.01),
                      AppColors.black.withOpacity(0.03),
                      AppColors.black.withOpacity(0.04),
                      AppColors.black.withOpacity(0.03),
                      AppColors.white.withOpacity(0.01),
                    ],
                  ),
                ),
              ),
            ),
            Positioned.fill(
              child: Container(
                decoration: BoxDecoration(
                  borderRadius: BorderRadius.circular(radius),
                  border: Border.all(color: AppColors.white.withOpacity(0.2)),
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
