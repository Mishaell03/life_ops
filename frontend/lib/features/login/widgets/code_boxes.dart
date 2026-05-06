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

  const OtpCodeInput({
    super.key,
    this.length = 4,
    this.height = 80,
    this.width = 55,
    this.padding = 13,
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
    _controllers = List.generate(widget.length, (_) => TextEditingController());
    _focusNodes = List.generate(widget.length, (_) => FocusNode());
    _keyboardFocusNodes = List.generate(
      widget.length,
          (_) => FocusNode(skipTraversal: true),
    );
  }

  @override
  void dispose() {
    for (final c in _controllers) {
      c.dispose();
    }
    for (final f in _focusNodes) {
      f.dispose();
    }
    for (final f in _keyboardFocusNodes) {
      f.dispose();
    }
    super.dispose();
  }

  void _notifyCodeChanged() {
    final code = _controllers.map((e) => e.text).join();
    widget.onChanged?.call(code);

    if (!_controllers.any((c) => c.text.isEmpty)) {
      widget.onCompleted?.call(code);
    }
  }

  void _focusField(int index, {bool selectExisting = false}) {
    if (index < 0 || index >= widget.length) return;

    _focusNodes[index].requestFocus();
    final text = _controllers[index].text;

    if (selectExisting && text.isNotEmpty) {
      _controllers[index].selection = TextSelection(
        baseOffset: 0,
        extentOffset: text.length,
      );
    } else {
      _controllers[index].selection = TextSelection.collapsed(
        offset: text.length,
      );
    }
  }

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

  void _onChanged(String value, int index) {
    if (value.length > 1) {
      final chars = value.characters.toList();

      for (int i = 0; i < chars.length && index + i < widget.length; i++) {
        _controllers[index + i].text = chars[i];
        _controllers[index + i].selection =
        const TextSelection.collapsed(offset: 1);
      }

      final next = index + chars.length;
      if (next < widget.length) {
        _focusField(
          next,
          selectExisting: _controllers[next].text.isNotEmpty,
        );
      } else {
        _focusNodes[widget.length - 1].unfocus();
      }

      _notifyCodeChanged();
      setState(() {});
      return;
    }

    if (value.isNotEmpty) {
      _replaceCurrentAndMoveNext(value, index);
      return;
    }

    _controllers[index].selection = const TextSelection.collapsed(offset: 0);
    _notifyCodeChanged();
    setState(() {});
  }

  void _onKeyEvent(KeyEvent event, int index) {
    if (event is! KeyDownEvent) return;

    if (event.logicalKey == LogicalKeyboardKey.backspace) {
      final currentText = _controllers[index].text;

      if (currentText.isNotEmpty) {
        _controllers[index].clear();
        _focusField(index);
        _notifyCodeChanged();
        setState(() {});
        return;
      }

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
          padding: EdgeInsets.only(right: index == widget.length - 1 ? 0 : 12),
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
                inputFormatters: [
                  FilteringTextInputFormatter.digitsOnly,
                  LengthLimitingTextInputFormatter(1),
                ],
                onTap: () {
                  if (_controllers[index].text.isNotEmpty) {
                    _controllers[index].selection = TextSelection(
                      baseOffset: 0,
                      extentOffset: _controllers[index].text.length,
                    );
                  } else {
                    _controllers[index].selection =
                    const TextSelection.collapsed(offset: 0);
                  }
                },
                onChanged: (value) => _onChanged(value, index),
                decoration: InputDecoration(
                  contentPadding: EdgeInsets.all(widget.padding),
                  enabledBorder: OutlineInputBorder(
                    borderRadius: BorderRadius.circular(16),
                    borderSide: BorderSide(
                      color: widget.borderColor,
                      width: 2,
                    ),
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