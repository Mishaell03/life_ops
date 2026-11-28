import 'dart:ui';

class LiquidGlassController {
  void Function({int? animationTimeMillisecond, VoidCallback? onComplete})?
      _showLiquidGlass;
  void Function({int? animationTimeMillisecond, VoidCallback? onComplete})?
      _hideLiquidGlass;
  void Function()? _resetLiquidGlassPosition;
  void attach({
    required void Function(
            {int? animationTimeMillisecond, VoidCallback? onComplete})
        showLiquidGlass,
    required void Function(
            {int? animationTimeMillisecond, VoidCallback? onComplete})
        hideLiquidGlass,
    required void Function() resetLiquidGlassPosition,
  }) {
    _showLiquidGlass = showLiquidGlass;
    _hideLiquidGlass = hideLiquidGlass;
    _resetLiquidGlassPosition = resetLiquidGlassPosition;
  }

  void detach() {
    _showLiquidGlass = null;
    _hideLiquidGlass = null;
    _resetLiquidGlassPosition = null;
  }
  void showLiquidGlass(
      {int? animationTimeMillisecond, VoidCallback? onComplete}) {
    _showLiquidGlass?.call(
      animationTimeMillisecond: animationTimeMillisecond,
      onComplete: onComplete,
    );
  }
  void hideLiquidGlass(
      {int? animationTimeMillisecond, VoidCallback? onComplete}) {
    _hideLiquidGlass?.call(
      animationTimeMillisecond: animationTimeMillisecond,
      onComplete: onComplete,
    );
  }
  void resetLiquidGlassPosition() {
    _resetLiquidGlassPosition?.call();
  }
}
