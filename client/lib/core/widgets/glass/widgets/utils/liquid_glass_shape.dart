import 'package:flutter/material.dart';
import 'package:frontend/core/components/theme.dart';
import '../../widgets/utils/liquid_glass_light_mode.dart';

abstract class LiquidGlassShape {
  final double borderWidth;
  final double borderSoftness;
  final Color? borderColor;
  final double lightIntensity;
  final double oneSideLightIntensity;
  final Color lightColor;
  final Color shadowColor;
  final double lightDirection;
  final LiquidGlassLightMode lightMode;

  const LiquidGlassShape({
    this.borderWidth = 1.0,
    this.borderSoftness = 1.0,
    this.borderColor,
    this.lightIntensity = 1.0,
    this.oneSideLightIntensity = 0,
    this.lightColor = AppColors.transparent,
    this.shadowColor = AppColors.transparent,
    this.lightDirection = 0.0,
    this.lightMode = LiquidGlassLightMode.edge,
  });
}

class RoundedRectangleShape extends LiquidGlassShape {
  final double cornerRadius;
  const RoundedRectangleShape(
      {this.cornerRadius = 50.0,
      super.borderWidth,
      super.borderSoftness,
      super.borderColor,
      super.lightIntensity,
      super.oneSideLightIntensity,
      super.lightColor,
      super.shadowColor,
      super.lightDirection,
      super.lightMode});
}

class SuperellipseShape extends LiquidGlassShape {
  final double curveExponent;

  const SuperellipseShape(
      {this.curveExponent = 3.0,
      super.borderWidth,
      super.borderSoftness,
      super.borderColor,
      super.lightIntensity,
      super.oneSideLightIntensity,
      super.lightColor,
      super.shadowColor,
      super.lightDirection,
      super.lightMode});
}
