import 'package:flutter/widgets.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:qr/qr.dart';

enum AppQrType { none, icon, widget }

class AppQrService {
  const AppQrService._();

  // qr матрица строки
  static QrImage generate(String data) {
    final qrCode = QrCode.fromData(
      data: data,
      errorCorrectLevel: QrErrorCorrectLevel.Q,
    );

    return QrImage(qrCode);
  }

  // qr виждет
  static Widget widget({
    required String data,
    double size = 300,
    Color bgColor = AppColors.glass,
    Color startColorGradient = AppColors.accent,
    Color endColorGradient = AppColors.white,

    // скругление частиц qr
    double moduleRadius = 0.4,

    AppQrType centerType = AppQrType.none,
    IconData? icon,
    Color centerBgColor = AppColors.transparent,
    Color iconColor = AppColors.accentLight,
    double centerSize = 55,
    double iconSize = 50,
    Widget? centerWidget,

    // скругление всего qr
    double borderRadius = 24,
  }) {
    final qrImage = generate(data);

    return LayoutBuilder(
      builder: (context, constraints) {
        final double qrSize = constraints.maxWidth < size
            ? constraints.maxWidth
            : size;

        // коэффициент уменьшения
        final double scale = qrSize / size;

        // если QR уменьшился, центр тоже уменьшается
        final double realCenterSize = centerSize * scale;

        // размер иконки
        final double realIconSize = iconSize * scale;

        final effectiveCenterType = centerType == AppQrType.none && icon != null
            ? AppQrType.icon
            : centerType;

        Widget? resolvedCenterChild;

        // центральная иконка
        if (effectiveCenterType == AppQrType.icon && icon != null) {
          resolvedCenterChild = Container(
            width: realCenterSize,
            height: realCenterSize,
            decoration: BoxDecoration(
              color: centerBgColor,
              shape: BoxShape.circle,
            ),
            child: Icon(icon, color: iconColor, size: realIconSize),
          );
        }

        // центральный виджет
        if (effectiveCenterType == AppQrType.widget && centerWidget != null) {
          resolvedCenterChild = SizedBox(
            width: realCenterSize,
            height: realCenterSize,
            child: FittedBox(fit: BoxFit.contain, child: centerWidget),
          );
        }

        return SizedBox(
          width: qrSize,
          height: qrSize,

          child: Stack(
            alignment: Alignment.center,
            children: [
              CustomPaint(
                size: Size.square(qrSize),
                painter: _AppQrPainter(
                  qrImage: qrImage,
                  bgColor: bgColor,
                  startColor: startColorGradient,
                  endColor: endColorGradient,
                  moduleRadius: moduleRadius,

                  // если центрального виджета нет, то область под лого не очищаем
                  centerSize: resolvedCenterChild == null ? 0 : realCenterSize,

                  // скругление уменьшается вместе с QR
                  borderRadius: borderRadius * scale,
                ),
              ),

              // вывод иконки/центрального виджета
              ?resolvedCenterChild,
            ],
          ),
        );
      },
    );
  }
}

class _AppQrPainter extends CustomPainter {
  final QrImage qrImage;
  final Color bgColor;
  final Color startColor;
  final Color endColor;
  final double moduleRadius;
  final double centerSize;
  final double borderRadius;

  const _AppQrPainter({
    required this.qrImage,
    required this.bgColor,
    required this.startColor,
    required this.endColor,
    required this.moduleRadius,
    required this.centerSize,
    required this.borderRadius,
  });

  @override
  void paint(Canvas canvas, Size size) {
    final int moduleCount = qrImage.moduleCount;

    canvas.saveLayer(Offset.zero & size, Paint());

    final bgPaint = Paint()
      ..color = bgColor
      ..style = PaintingStyle.fill;

    // фон qr кода
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        Offset.zero & size,
        Radius.circular(borderRadius),
      ),
      bgPaint,
    );

    // отступы
    final double padding = size.width * 0.06;
    final double qrSize = size.width - padding * 2;
    final double moduleSize = qrSize / moduleCount;

    // градиент qr
    final qrPaint = Paint()
      ..shader = LinearGradient(
        begin: Alignment.topLeft,
        end: Alignment.bottomRight,
        colors: [startColor, endColor],
      ).createShader(Offset.zero & size)
      ..style = PaintingStyle.fill;

    // рисование по точкам qr
    _drawModules(
      canvas: canvas,
      paint: qrPaint,
      padding: padding,
      moduleSize: moduleSize,
      moduleCount: moduleCount,
      size: size,
    );

    // левый верхний квадрат
    _finderPattern(
      canvas: canvas,
      paint: qrPaint,
      padding: padding,
      moduleSize: moduleSize,
      startRow: 0,
      startColumn: 0,
    );

    // правый верхний квадрат
    _finderPattern(
      canvas: canvas,
      paint: qrPaint,
      padding: padding,
      moduleSize: moduleSize,
      startRow: 0,
      startColumn: moduleCount - 7,
    );

    // левый нижний квадрат
    _finderPattern(
      canvas: canvas,
      paint: qrPaint,
      padding: padding,
      moduleSize: moduleSize,
      startRow: moduleCount - 7,
      startColumn: 0,
    );

    _cutOutCenterArea(canvas, size);

    canvas.restore();
  }

  // проверка на закрашивание точки qr
  bool _isDark(int row, int column) {
    return qrImage.isDark(row, column);
  }

  // проверка на большие квадраты (finderPatterns)
  bool _isFinderPattern(int row, int column, int moduleCount) {
    final bool topLeft = row < 7 && column < 7;
    final bool topRight = row < 7 && column >= moduleCount - 7;
    final bool bottomLeft = row >= moduleCount - 7 && column < 7;

    return topRight || topLeft || bottomLeft;
  }

  bool _isInsideCenterArea(Rect rect, Size size) {
    // если <= 0, => лого нет
    if (centerSize <= 0) return false;

    // центр всего QR
    final center = Offset(size.width / 2, size.height / 2);

    // центр текущей qr-клетки
    final rectCenter = rect.center;

    // радиус выреза под лого
    final radius = centerSize / 2;

    // расстояние от центра QR до центра текущей клетки
    final distance = (rectCenter - center).distance;

    // если клетка попадает внутрь круга — не рисуем её
    return distance <= radius + 5;
  }

  void _finderPattern({
    required Canvas canvas,
    required Paint paint,
    required double padding,
    required double moduleSize,
    required int startRow,
    required int startColumn,
  }) {
    // координаты большого qr-блока
    final double x = padding + startColumn * moduleSize;
    final double y = padding + startRow * moduleSize;

    // размеры
    final double outerSize = moduleSize * 7;
    final double insideSize = moduleSize * 4.6;
    final double centerSize = moduleSize * 2.45;

    // внешний прямоугольник
    final outerRect = Rect.fromLTWH(x, y, outerSize, outerSize);

    // внутренний прямоугольник вырезан из внешнего блока
    final insideRect = Rect.fromCenter(
      center: outerRect.center,
      width: insideSize,
      height: insideSize,
    );

    // центральный цветной прямоугольник
    final centerRect = Rect.fromCenter(
      center: outerRect.center,
      width: centerSize,
      height: centerSize,
    );

    // внешний скруглённый блок
    final outerRRect = RRect.fromRectAndRadius(
      outerRect,
      Radius.circular(moduleSize * 2.1),
    );

    // внутренний скруглённый вырез
    final insideRRect = RRect.fromRectAndRadius(
      insideRect,
      Radius.circular(moduleSize * 1.55),
    );

    // Path внешнего блока
    final outerPath = Path()..addRRect(outerRRect);

    // Path внутреннего выреза
    final insidePath = Path()..addRRect(insideRRect);

    // форма рамки -> внешний блок минус внутренний блок
    final finderRingPath = Path.combine(
      PathOperation.difference,
      outerPath,
      insidePath,
    );

    // рисуем только рамку
    canvas.drawPath(finderRingPath, paint);

    // вырезаем внутреннюю часть из всего слоя QR, включая фон
    canvas.drawRRect(
      insideRRect,
      Paint()
        ..blendMode = BlendMode.clear
        ..style = PaintingStyle.fill,
    );

    // рисуем центральный цветной блок
    canvas.drawRRect(
      RRect.fromRectAndRadius(centerRect, Radius.circular(moduleSize * 0.85)),
      paint,
    );
  }

  void _cutOutCenterArea(Canvas canvas, Size size) {
    if (centerSize <= 0) return;

    canvas.drawCircle(
      Offset(size.width / 2, size.height / 2),
      centerSize / 2 + 5,
      Paint()
        ..blendMode = BlendMode.clear
        ..style = PaintingStyle.fill,
    );
  }

  // рисование по точкам qr
  void _drawModules({
    required Canvas canvas,
    required Paint paint,
    required double padding,
    required double moduleSize,
    required int moduleCount,
    required Size size,
  }) {
    final radius = Radius.circular(moduleSize * moduleRadius);

    for (int row = 0; row < moduleCount; row++) {
      for (int column = 0; column < moduleCount; column++) {
        // проверка на пустую клетку
        if (!_isDark(row, column)) continue;

        // проверка на угловые квадраты
        if (_isFinderPattern(row, column, moduleCount)) continue;

        final double x = padding + column * moduleSize;
        final double y = padding + row * moduleSize;

        final rect = Rect.fromLTWH(x, y, moduleSize, moduleSize);

        // проверка на лого
        if (_isInsideCenterArea(rect, size)) continue;

        // скругленный qr
        canvas.drawRRect(RRect.fromRectAndRadius(rect, radius), paint);

        // перемычка между точкой справа (чтобы не точки были)
        if (column + 1 < moduleCount && _isDark(row, column + 1)) {
          // начинаем с середины текущего модуля (остальное уже проверено ранее)
          final bridge = Rect.fromLTWH(
            x + moduleSize / 2,
            y,
            moduleSize,
            moduleSize,
          );

          // не рисуем если попадает на лого
          if (!_isInsideCenterArea(bridge, size)) {
            canvas.drawRRect(RRect.fromRectAndRadius(bridge, radius), paint);
          }
        }

        // перемычка между точкой снизу
        if (row + 1 < moduleCount && _isDark(row + 1, column)) {
          final bridge = Rect.fromLTWH(
            x,
            y + moduleSize / 2,
            moduleSize,
            moduleSize,
          );

          // не рисуем если попадает на лого
          if (!_isInsideCenterArea(bridge, size)) {
            canvas.drawRRect(RRect.fromRectAndRadius(bridge, radius), paint);
          }
        }
      }
    }
  }

  @override
  bool shouldRepaint(covariant _AppQrPainter oldDelegate) {
    return oldDelegate.qrImage != qrImage ||
        oldDelegate.bgColor != bgColor ||
        oldDelegate.startColor != startColor ||
        oldDelegate.endColor != endColor ||
        oldDelegate.moduleRadius != moduleRadius ||
        oldDelegate.centerSize != centerSize ||
        oldDelegate.borderRadius != borderRadius;
  }
}
