import 'dart:ui' as ui;
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:frontend/core/widgets/glass/controllers/liquid_glass_view_controller.dart';
import 'package:frontend/core/widgets/glass/widgets/liquid_glass.dart';
import 'package:frontend/core/widgets/glass/widgets/utils/liquid_glass_refresh_rate.dart';

// Main container that renders LiquidGlass lenses on top of a background
class LiquidGlassView extends StatefulWidget {
  final LiquidGlassViewController? controller;
  final List<LiquidGlass> children;
  final double pixelRatio;
  final bool realTimeCapture;
  final bool useSync;
  final Widget backgroundWidget;

  /// - [low] = ~10 FPS (energy saving)
  /// - [medium] = ~24 FPS (balanced)
  /// - [high] = ~60 FPS (smooth)
  /// - [deviceRefreshRate] = tries to match the display refresh rate
  final LiquidGlassRefreshRate refreshRate;
  final ScrollController? scrollController;

  const LiquidGlassView({
    super.key,
    this.controller,
    required this.backgroundWidget,
    required this.children,
    this.pixelRatio = 1.0,
    this.realTimeCapture = true,
    this.useSync = true,
    this.refreshRate = LiquidGlassRefreshRate.deviceRefreshRate,
    this.scrollController,
  });

  @override
  State<LiquidGlassView> createState() => _LiquidGlassViewState();
}

class _LiquidGlassViewState extends State<LiquidGlassView>
    with SingleTickerProviderStateMixin {
  final GlobalKey _repaintKey = GlobalKey();
  ui.Image? _image;
  ui.FragmentProgram? _mainProgram;
  ui.FragmentProgram? _borderProgram;
  Map<String, dynamic> _shaders = {};
  late final AnimationController _controller;
  bool _realtimeCaptureEnabled = false;
  bool isWeb = kIsWeb;

  double _scrollOffset = 0;
  late final ScrollController _internalScrollController;

  @override
  void initState() {
    super.initState();
    _realtimeCaptureEnabled = widget.realTimeCapture;

    DateTime lastCaptureTime = DateTime.now();

    _controller =
        AnimationController(vsync: this, duration: const Duration(days: 2))
          ..addListener(() async {
            if (!_realtimeCaptureEnabled) return;
            final interval = _refreshInterval;
            if (interval == null) {
              await _captureWidgetSafe();
              return;
            }
            final now = DateTime.now();
            if (now.difference(lastCaptureTime) >= interval) {
              lastCaptureTime = now;
              await _captureWidgetSafe();
            }
          });
    widget.controller?.attach(
      captureOnce: _captureOnce,
      startRealtime: _startRealtimeCapture,
      stopRealtime: _stopRealtimeCapture,
    );

    _loadShaders().then((_) {
      WidgetsBinding.instance.addPostFrameCallback((_) async {
        await _captureWidgetSafe();
        setState(() {});
      });
      _controller.forward();
    });

    widget.scrollController?.addListener(() {
      if (mounted) {
        setState(() {
          _scrollOffset = widget.scrollController!.offset;
        });
      }
    });
    _internalScrollController = widget.scrollController ?? ScrollController();

    _internalScrollController.addListener(() {
      if (mounted) {
        setState(() {
          _scrollOffset = _internalScrollController.offset;
        });
      }
    });
  }

  Duration? get _refreshInterval {
    switch (widget.refreshRate) {
      case LiquidGlassRefreshRate.low:
        return const Duration(milliseconds: 100); // ~10 FPS
      case LiquidGlassRefreshRate.medium:
        return const Duration(milliseconds: 42); // ~24 FPS
      case LiquidGlassRefreshRate.high:
        return const Duration(milliseconds: 16); // ~60 FPS
      case LiquidGlassRefreshRate.deviceRefreshRate:
        return null; // no throttling → capture every frame
    }
  }

  @override
  void didUpdateWidget(covariant LiquidGlassView oldWidget) {
    super.didUpdateWidget(oldWidget);

    if (isWeb && widget.children.length != oldWidget.children.length) {
      _recreateWebShaders(widget.children.length);
    }
    if (widget.realTimeCapture != oldWidget.realTimeCapture) {
      _realtimeCaptureEnabled = widget.realTimeCapture;
    }
  }

  Size get captureSize {
    final renderBox =
        _repaintKey.currentContext?.findRenderObject() as RenderBox?;
    return renderBox?.size ?? Size.zero;
  }

  Future<void> _loadProgramsOnce() async {
    _mainProgram ??= await ui.FragmentProgram.fromAsset(
      'assets/shaders/liquid_glass.frag',
    );
    _borderProgram ??= await ui.FragmentProgram.fromAsset(
      'assets/shaders/liquid_glass_border.frag',
    );
  }

  List<ui.FragmentShader> _createShaderList(
    ui.FragmentProgram program,
    int count,
  ) {
    return List.generate(count, (_) => program.fragmentShader());
  }

  Future<void> _loadShaders() async {
    await _loadProgramsOnce();

    final main = _mainProgram!;
    final border = _borderProgram!;

    if (isWeb) {
      final count = widget.children.length;

      _shaders = {
        'liquid_glass_list': _createShaderList(main, count),
        'liquid_glass_border_list': _createShaderList(border, count),
      };
    } else {
      _shaders = {
        'liquid_glass': main.fragmentShader(),
        'liquid_glass_border': border.fragmentShader(),
      };
    }
  }

  Future<void> _recreateWebShaders(int newCount) async {
    if (!isWeb) return;

    final main = _mainProgram!;
    final border = _borderProgram!;

    setState(() {
      _shaders['liquid_glass_list'] = _createShaderList(main, newCount);
      _shaders['liquid_glass_border_list'] = _createShaderList(
        border,
        newCount,
      );
    });
  }

  Future<void> _captureWidgetSafe() async {
    try {
      final context = _repaintKey.currentContext;
      if (context == null) return;

      final boundary = context.findRenderObject();
      if (boundary is RenderRepaintBoundary && boundary.attached) {
        await WidgetsBinding.instance.endOfFrame;
        if (context.mounted) {
          double devicePixelRatio = MediaQuery.of(context).devicePixelRatio;
          double pixelRatio = widget.pixelRatio <= 0
              ? devicePixelRatio
              : widget.pixelRatio;
          if (pixelRatio > devicePixelRatio) {
            pixelRatio = devicePixelRatio;
          }
          if (widget.useSync) {
            _image = boundary.toImageSync(pixelRatio: pixelRatio);
          } else {
            _image = await boundary.toImage(pixelRatio: pixelRatio);
          }
        }
      }
    } catch (_) {}
  }

  Future<void> _captureOnce() async {
    await _captureWidgetSafe();
    if (mounted) setState(() {});
  }

  void _startRealtimeCapture() {
    setState(() {
      _realtimeCaptureEnabled = true;
    });
  }

  void _stopRealtimeCapture() {
    setState(() {
      _realtimeCaptureEnabled = false;
    });
  }

  @override
  void dispose() {
    widget.controller?.detach();
    _controller.dispose();
    if (widget.scrollController == null) {
      _internalScrollController.dispose();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: MediaQuery.of(context).size.width,
      height: MediaQuery.of(context).size.height,
      child: Stack(
        fit: StackFit.expand,
        children: [
          RepaintBoundary(key: _repaintKey, child: widget.backgroundWidget),
          AnimatedBuilder(
            animation: _controller,
            builder: (context, s) {
              return Stack(
                children: [
                  ...widget.children.asMap().entries.map((entry) {
                    if (_shaders.length > 1 && _image != null) {
                      final index = entry.key;
                      final child = entry.value;

                      return LiquidGlassWidget(
                        config: child,
                        parentSize: captureSize,
                        scrollOffset: _scrollOffset,
                        sharedShader: isWeb
                            ? (_shaders['liquid_glass_list']
                                  as List<ui.FragmentShader>)[index]
                            : _shaders['liquid_glass'],
                        border: isWeb
                            ? (_shaders['liquid_glass_border_list']
                                  as List<ui.FragmentShader>)[index]
                            : _shaders['liquid_glass_border'],
                        sharedImage: _image!,
                      );
                    } else {
                      return const SizedBox.shrink();
                    }
                  }),
                ],
              );
            },
          ),
        ],
      ),
    );
  }
}
