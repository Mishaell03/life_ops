import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:frontend/core/components/theme.dart';

class OtpCodeInput extends StatefulWidget {
  final int length;
  final ValueChanged<String>? onCompleted;
  final ValueChanged<String>? onChanged;

  final Color borderColor;
  final Color focusedBorderColor;

  final double height;
  final double width;
  final double padding;
  final double gap;

  const OtpCodeInput({
    super.key,
    this.length = 4,
    this.height = 80,
    this.width = 55,
    this.padding = 13,
    this.gap = 12,
    this.onCompleted,
    this.onChanged,
    required this.borderColor,
    required this.focusedBorderColor,
  });

  @override
  State<OtpCodeInput> createState() => _OtpCodeInputState();
}

class _OtpCodeInputState extends State<OtpCodeInput> {
  late final List<TextEditingController> _controllers;
  late final List<FocusNode> _focusNodes;
  late final List<FocusNode> _keyboardFocusNodes;

  @override
  void initState() {
    super.initState();
    // для ячейки OTP
    _controllers = List.generate(widget.length, (_) => TextEditingController());

    // FocusNode для самих TextField
    _focusNodes = List.generate(widget.length, (_) => FocusNode());

    // FocusNode для KeyboardListener
    _keyboardFocusNodes = List.generate(
      widget.length,
      (_) => FocusNode(skipTraversal: true),
    );
  }

  @override
  void dispose() {
    for (final controller in _controllers) {
      controller.dispose();
    }

    for (final focusNode in _focusNodes) {
      focusNode.dispose();
    }

    for (final focusNode in _keyboardFocusNodes) {
      focusNode.dispose();
    }

    super.dispose();
  }

  // собирает весь код и вызывает callbacks
  void _notifyCodeChanged() {
    final code = _controllers.map((controller) => controller.text).join();

    widget.onChanged?.call(code);

    final isCompleted = !_controllers.any(
      (controller) => controller.text.isEmpty,
    );

    if (isCompleted) {
      widget.onCompleted?.call(code);
    }
  }

  // перевод фокуса на нужную ячейку
  void _focusField(int index, {bool selectExisting = false}) {
    if (index < 0 || index >= widget.length) return;

    _focusNodes[index].requestFocus();

    final text = _controllers[index].text;

    // если в ячейке уже есть цифра — выделяем её
    if (selectExisting && text.isNotEmpty) {
      _controllers[index].selection = TextSelection(
        baseOffset: 0,
        extentOffset: text.length,
      );
      return;
    }

    _controllers[index].selection = TextSelection.collapsed(
      offset: text.length,
    );
  }

  // заменяет цифру -> переводит фокус дальше
  void _replaceCurrentAndMoveNext(String value, int index) {
    if (value.isEmpty) return;

    final digit = value.characters.last;

    _controllers[index].text = digit;
    _controllers[index].selection = const TextSelection.collapsed(offset: 1);

    if (index < widget.length - 1) {
      _focusField(
        index + 1,
        selectExisting: _controllers[index + 1].text.isNotEmpty,
      );
    } else {
      _focusNodes[index].unfocus();
    }

    _notifyCodeChanged();
    setState(() {});
  }

  // вставка из буфера
  void _pasteCode(String value, int startIndex) {
    final digits = value.replaceAll(RegExp(r'\D'), '');

    if (digits.isEmpty) return;

    for (int i = 0; i < digits.length && startIndex + i < widget.length; i++) {
      final targetIndex = startIndex + i;

      _controllers[targetIndex].text = digits[i];
      _controllers[targetIndex].selection = const TextSelection.collapsed(
        offset: 1,
      );
    }

    final nextIndex = startIndex + digits.length;

    if (nextIndex < widget.length) {
      _focusField(
        nextIndex,
        selectExisting: _controllers[nextIndex].text.isNotEmpty,
      );
    } else {
      _focusNodes[widget.length - 1].unfocus();
    }

    _notifyCodeChanged();
    setState(() {});
  }

  // ввод в TextField
  void _onChanged(String value, int index) {
    // несколько символов -> по ячейкам
    if (value.length > 1) {
      _pasteCode(value, index);
      return;
    }

    // 1 цифра -> записываем и двигаемся дальше
    if (value.isNotEmpty) {
      _replaceCurrentAndMoveNext(value, index);
      return;
    }

    // поле очистили
    _controllers[index].selection = const TextSelection.collapsed(offset: 0);
    _notifyCodeChanged();
    setState(() {});
  }

  // клав: backspace, стрелки влево/вправо
  void _onKeyEvent(KeyEvent event, int index) {
    if (event is! KeyDownEvent) return;

    if (event.logicalKey == LogicalKeyboardKey.arrowLeft) {
      if (index > 0) {
        _focusField(
          index - 1,
          selectExisting: _controllers[index - 1].text.isNotEmpty,
        );
      }
      return;
    }

    if (event.logicalKey == LogicalKeyboardKey.arrowRight) {
      if (index < widget.length - 1) {
        _focusField(
          index + 1,
          selectExisting: _controllers[index + 1].text.isNotEmpty,
        );
      }
      return;
    }

    if (event.logicalKey == LogicalKeyboardKey.backspace) {
      final currentText = _controllers[index].text;

      // чистим текущую
      if (currentText.isNotEmpty) {
        _controllers[index].clear();
        _focusField(index);
        _notifyCodeChanged();
        setState(() {});
        return;
      }

      // текущая пустая -> чистим предыдущую и переходим назад
      if (index > 0) {
        _controllers[index - 1].clear();
        _focusField(index - 1);
        _notifyCodeChanged();
        setState(() {});
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisAlignment: MainAxisAlignment.center,
      children: List.generate(widget.length, (index) {
        return Padding(
          padding: EdgeInsets.only(
            right: index == widget.length - 1 ? 0 : widget.gap,
          ),
          child: SizedBox(
            width: widget.width,
            height: widget.height,
            child: KeyboardListener(
              focusNode: _keyboardFocusNodes[index],
              onKeyEvent: (event) => _onKeyEvent(event, index),
              child: TextField(
                controller: _controllers[index],
                focusNode: _focusNodes[index],
                textAlign: TextAlign.center,
                keyboardType: TextInputType.number,
                textInputAction: index == widget.length - 1
                    ? TextInputAction.done
                    : TextInputAction.next,
                style: AppText.medium_24a,

                inputFormatters: [FilteringTextInputFormatter.digitsOnly],

                onTap: () {
                  final text = _controllers[index].text;

                  if (text.isNotEmpty) {
                    _controllers[index].selection = TextSelection(
                      baseOffset: 0,
                      extentOffset: text.length,
                    );
                    return;
                  }

                  _controllers[index].selection = const TextSelection.collapsed(
                    offset: 0,
                  );
                },

                onChanged: (value) => _onChanged(value, index),

                decoration: InputDecoration(
                  contentPadding: EdgeInsets.all(widget.padding),
                  enabledBorder: OutlineInputBorder(
                    borderRadius: BorderRadius.circular(16),
                    borderSide: BorderSide(color: widget.borderColor, width: 2),
                  ),
                  focusedBorder: OutlineInputBorder(
                    borderRadius: BorderRadius.circular(16),
                    borderSide: BorderSide(
                      color: widget.focusedBorderColor,
                      width: 3,
                    ),
                  ),
                ),
              ),
            ),
          ),
        );
      }),
    );
  }
}
