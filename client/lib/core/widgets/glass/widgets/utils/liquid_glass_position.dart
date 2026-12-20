import 'package:flutter/material.dart';

abstract class LiquidGlassPosition {
  const LiquidGlassPosition();
  Offset resolve(Size parentSize, Size lensSize);
}

class LiquidGlassOffsetPosition extends LiquidGlassPosition {
  final double? left;
  final double? top;
  final double? right;
  final double? bottom;

  const LiquidGlassOffsetPosition({
    this.left,
    this.top,
    this.right,
    this.bottom,
  });

  @override
  Offset resolve(Size parentSize, Size lensSize) {
    final double dx;
    final double dy;

    if (left != null) {
      dx = left!;
    } else if (right != null) {
      dx = parentSize.width - lensSize.width - right!;
    } else {
      dx = 0.0;
    }

    // Y position: prefer top, otherwise compute from bottom
    if (top != null) {
      dy = top!;
    } else if (bottom != null) {
      dy = parentSize.height - lensSize.height - bottom!;
    } else {
      dy = 0.0;
    }

    return Offset(dx, dy);
  }
}

class LiquidGlassAlignPosition extends LiquidGlassPosition {
  final Alignment alignment;
  final EdgeInsets margin;

  const LiquidGlassAlignPosition({
    required this.alignment,
    this.margin = EdgeInsets.zero,
  });

  @override
  Offset resolve(Size parentSize, Size lensSize) {
    final double availableWidth =
        parentSize.width - lensSize.width - margin.left - margin.right;
    final double availableHeight =
        parentSize.height - lensSize.height - margin.top - margin.bottom;
    final double dx = margin.left + (alignment.x + 1) / 2 * availableWidth;
    final double dy = margin.top + (alignment.y + 1) / 2 * availableHeight;

    return Offset(dx, dy);
  }
}
