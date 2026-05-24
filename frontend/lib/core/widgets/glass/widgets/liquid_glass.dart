import 'dart:math';
import 'dart:ui' as ui;
import 'package:flutter/material.dart';
import 'package:frontend/core/widgets/glass/widgets/painters/liquid_glass_painter.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_blur.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_position.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_shape.dart';
import 'package:frontend/core/widgets/glass/controllers/liquid_glass_controller.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:gradient_borders/box_borders/gradient_box_border.dart';
import '../widgets/utils/liquid_glass_refraction_mode.dart';

class LiquidGlass {
  final LiquidGlassController? controller;
  final double width;
  final double height;
  final double magnification;
  final LiquidGlassRefractionMode refractionMode;
  final double distortion;
  final double distortionWidth;
  final double diagonalFlip;
  final bool draggable;
  final Widget? child;
  final LiquidGlassPosition position;
  final LiquidGlassShape shape;
  final LiquidGlassBlur blur;
  final double chromaticAberration;
  final double saturation;
  final bool enableInnerRadiusTransparent;
  final bool visibility;
  final Color color;
  final bool outOfBoundaries;

  const LiquidGlass({
    this.controller,
    this.width = 200,
    this.height = 100,
    this.magnification = 1,
    this.distortion = 0.1,
    this.distortionWidth = 30,
    this.enableInnerRadiusTransparent = false,
    this.diagonalFlip = 0,
    this.draggable = false,
    this.child,
    required this.position,
    this.shape = const RoundedRectangleShape(),
    this.blur = const LiquidGlassBlur(),
    this.chromaticAberration = 0.003,
    this.saturation = 1.0,
    this.refractionMode = LiquidGlassRefractionMode.shapeRefraction,
    this.visibility = true,
    this.color = AppColors.transparent,
    this.outOfBoundaries = false,
  });
}

class LiquidGlassWidget extends StatefulWidget {
  final Size parentSize;
  final LiquidGlass config;
  final ui.FragmentShader? sharedShader;
  final ui.FragmentShader? border;
  final double scrollOffset;
  final ui.Image? sharedImage;
  final ScrollController? scrollController;

  const LiquidGlassWidget({
    super.key,
    required this.parentSize,
    required this.config,
    this.sharedShader,
    this.sharedImage,
    this.scrollOffset = 0,
    this.border,
    this.scrollController,
  });

  @override
  State<LiquidGlassWidget> createState() => _LiquidGlassWidgetState();
}

class _LiquidGlassWidgetState extends State<LiquidGlassWidget>
    with SingleTickerProviderStateMixin {
  late final ValueNotifier<Offset> _touchNotifier;
  late AnimationController _animController;
  double _internalScrollOffset = 0;

  @override
  void initState() {
    super.initState();
    _animController = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 600),
      value: widget.config.visibility ? 0 : 1, // initial value
    );
    widget.config.controller?.attach(
      showLiquidGlass: _showLiquidGlass,
      hideLiquidGlass: _hideLiquidGlass,
      resetLiquidGlassPosition: _resetLiquidGlassPosition,
    ); // Resolve initial position
    final initialPosition = widget.config.position.resolve(
      widget.parentSize,
      Size(widget.config.width, widget.config.height),
    );
    _touchNotifier = ValueNotifier<Offset>(initialPosition);

    widget.scrollController?.addListener(() {
      if (mounted) {
        setState(() {
          _internalScrollOffset = widget.scrollController!.offset;
        });
      }
    });
  }

  void setPosition() {
    final initialPosition = widget.config.position.resolve(
      widget.parentSize,
      Size(widget.config.width, widget.config.height),
    );
    _touchNotifier.value = initialPosition;
  }

  void _hideLiquidGlass({
    int? animationTimeMillisecond,
    VoidCallback? onComplete,
  }) {
    final duration = Duration(milliseconds: animationTimeMillisecond ?? 600);

    if (duration.inMilliseconds == 0) {
      _animController.value = 1.0;
      if (onComplete != null) onComplete();
    } else {
      _animController.value = 0.0;
      _animController
          .animateTo(1, duration: duration, curve: Curves.easeInOut)
          .whenComplete(() {
            if (onComplete != null) onComplete();
          });
    }
  }

  void _showLiquidGlass({
    int? animationTimeMillisecond,
    VoidCallback? onComplete,
  }) {
    final duration = Duration(milliseconds: animationTimeMillisecond ?? 600);

    if (duration.inMilliseconds == 0) {
      // Jump instantly
      _animController.value = 0.0;
      if (onComplete != null) onComplete();
    } else {
      _animController.value = 1.0;
      _animController
          .animateTo(0, duration: duration, curve: Curves.easeInOut)
          .whenComplete(() {
            if (onComplete != null) onComplete();
          });
    }
  }

  void _resetLiquidGlassPosition() {
    setPosition();
  }

  @override
  void didUpdateWidget(covariant LiquidGlassWidget oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!_animController.isAnimating &&
        widget.config.visibility != oldWidget.config.visibility) {
      if (widget.config.visibility) {
        if (_animController.isAnimating) _animController.stop();
        _animController.value = 0;
      } else {
        if (_animController.isAnimating) _animController.stop();
        _animController.value = 1;
      }
    }

    final parentSize = widget.parentSize;
    final oldParentSize = oldWidget.parentSize;
    final config = widget.config;
    if (parentSize.width != oldParentSize.width ||
        parentSize.height != oldParentSize.height ||
        config.width != oldWidget.config.width ||
        config.height != oldWidget.config.height ||
        config.position != oldWidget.config.position) {
      // Compute old and new resolved centers
      final oldResolvedPosition = oldWidget.config.position.resolve(
        oldParentSize,
        Size(oldWidget.config.width, oldWidget.config.height),
      );
      final resolvedPosition = config.position.resolve(
        parentSize,
        Size(config.width, config.height),
      );

      final Offset oldTouch = _touchNotifier.value;
      final Offset relative = Offset(
        (oldTouch.dx - oldResolvedPosition.dx) / oldParentSize.width,
        (oldTouch.dy - oldResolvedPosition.dy) / oldParentSize.height,
      );

      Offset newTouch = Offset(
        resolvedPosition.dx + relative.dx * parentSize.width,
        resolvedPosition.dy + relative.dy * parentSize.height,
      );

      final double maxX =
          parentSize.width - config.width.clamp(0.0, parentSize.width);
      final double maxY =
          parentSize.height - config.height.clamp(0.0, parentSize.height);

      newTouch = Offset(
        newTouch.dx.clamp(0.0, maxX),
        newTouch.dy.clamp(0.0, maxY),
      );

      _touchNotifier.value = newTouch;
    }
    if (!widget.config.outOfBoundaries) {
      final double maxX =
          parentSize.width - config.width.clamp(0.0, parentSize.width);
      final double maxY =
          parentSize.height - config.height.clamp(0.0, parentSize.height);

      _touchNotifier.value = Offset(
        _touchNotifier.value.dx.clamp(0.0, maxX),
        _touchNotifier.value.dy.clamp(0.0, maxY),
      );
    }
  }

  @override
  void dispose() {
    widget.config.controller?.detach();
    _touchNotifier.dispose();
    _animController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final radius = widget.config.shape is RoundedRectangleShape
        ? (widget.config.shape as RoundedRectangleShape).cornerRadius
        : 0.0;

    return (_animController.value < 1)
        ? Stack(
            children: [
              // Shader layer
              IgnorePointer(
                ignoring: true,
                child: SizedBox(
                  width: widget.parentSize.width,
                  height: widget.parentSize.height,
                  child: CustomPaint(
                    painter:
                        (widget.sharedShader != null &&
                            widget.sharedImage != null)
                        ? LiquidGlassPainter(
                            dragOffset: Offset(
                              _touchNotifier.value.dx,
                              _touchNotifier.value.dy + _internalScrollOffset,
                            ),
                            position: widget.config.position,
                            lensWidth: widget.config.width,
                            lensHeight:
                                widget.config.height +
                                (_internalScrollOffset * 0.02),
                            magnification:
                                (_animController.value) +
                                (widget.config.magnification *
                                    (1 - _animController.value)),
                            distortion:
                                widget.config.distortion +
                                (_internalScrollOffset * 0.00008),
                            distortionWidth:
                                (widget.config.distortionWidth -
                                _animController.value *
                                    widget.config.distortionWidth),
                            diagonalFlip: widget.config.diagonalFlip,
                            enableInnerRadiusTransparent:
                                widget.config.enableInnerRadiusTransparent,
                            draggable: widget.config.draggable,
                            parentSize: widget.parentSize,
                            border: widget.config.shape,
                            borderAlpha:
                                (1 - _animController.value) *
                                (1 + (_internalScrollOffset * 0.0005)),
                            blur: widget.config.blur,
                            color: widget.config.color,
                            shader: widget.sharedShader!,
                            image: widget.sharedImage!,
                            borderShader: widget.border,
                            chromaticAberration:
                                widget.config.chromaticAberration *
                                (1 - _animController.value),
                            saturation:
                                (_animController.value) +
                                (widget.config.saturation *
                                    (1 - _animController.value)),
                            refractionMode: widget.config.refractionMode,
                          )
                        : null,
                    child: const SizedBox.expand(),
                  ),
                ),
              ),
              // Draggable lens
              ValueListenableBuilder<Offset>(
                valueListenable: _touchNotifier,
                builder: (context, offset, child) {
                  return Transform.translate(
                    offset: Offset(
                      offset.dx,
                      offset.dy -
                          _internalScrollOffset +
                          sin(_internalScrollOffset * 0.01) * 2,
                    ),
                    child: SizedBox(
                      width: widget.config.width,
                      height: widget.config.height,
                      child: GestureDetector(
                        behavior: HitTestBehavior
                            .opaque, // ensures full area receives gestures
                        onPanUpdate: widget.config.draggable
                            ? (details) {
                                _touchNotifier.value += details.delta;
                              }
                            : null,
                        // child: ClipRRect(
                        //   borderRadius: BorderRadius.circular(
                        //     widget.config.shape is RoundedRectangleShape
                        //         ? (widget.config.shape as RoundedRectangleShape)
                        //               .cornerRadius
                        //         : 0,
                        //   ),
                        //   child:
                        //       widget.config.child ??
                        //       Container(color: Colors.transparent),
                        // ),
                        child: Container(
                          decoration: BoxDecoration(
                            borderRadius: BorderRadius.circular(radius),

                            border: GradientBoxBorder(
                              width: 1.4,
                              gradient: LinearGradient(
                                begin: Alignment.topLeft,
                                end: Alignment.bottomRight,
                                colors: [
                                  AppColors.white.withValues(alpha: 0.8),
                                  AppColors.white.withValues(alpha: 0.07),
                                  AppColors.white.withValues(alpha: 0.1),
                                  AppColors.white.withValues(alpha: 0.7),
                                ],
                                stops: [0, 0.3, 0.7, 0.9]
                              ),
                            ),
                          ),

                          child: Padding(
                            padding: const EdgeInsets.all(1.2),

                            child: ClipRRect(
                              borderRadius: BorderRadius.circular(radius - 1.2),

                              child: widget.config.child ??
                                  Container(
                                    color: Colors.transparent,
                                  ),
                            ),
                          ),
                        ),
                      ),
                    ),
                  );
                },
              ),
            ],
          )
        : SizedBox.shrink();
  }
}
