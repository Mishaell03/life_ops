import 'package:flutter/services.dart';
import 'package:phone_numbers_parser/phone_numbers_parser.dart';

class PhoneInputFormatter extends TextInputFormatter {
  const PhoneInputFormatter();

  static String normalize(String value) =>
      value.replaceAll(RegExp(r'[\s().-]'), '');

  static bool isValid(String value) {
    final normalized = normalize(value);
    if (!RegExp(r'^\+[1-9][0-9]{6,14}$').hasMatch(normalized)) return false;
    try {
      final phone = PhoneNumber.parse(normalized);
      return phone.international == normalized && phone.isValid();
    } catch (_) {
      return false;
    }
  }

  @override
  TextEditingValue formatEditUpdate(
    TextEditingValue oldValue,
    TextEditingValue newValue,
  ) {
    if (!newValue.composing.isCollapsed) return newValue;
    if (!RegExp(r'^[+0-9\s().-]*$').hasMatch(newValue.text)) return oldValue;

    final normalized = normalize(newValue.text);
    if (normalized.isEmpty) return const TextEditingValue();
    final international = normalized.startsWith('+')
        ? normalized
        : '+$normalized';
    if (!RegExp(r'^\+([1-9][0-9]{0,14})?$').hasMatch(international)) {
      return oldValue;
    }

    var formatted = international;
    try {
      final candidate = PhoneNumber.parse(international).format();
      // Маска не должна менять введенные цифры или добавлять местный префикс.
      if (normalize(candidate) == international) formatted = candidate;
    } catch (_) {
      // Пока код страны не введен полностью, оставляем международный префикс.
    }

    int selectionOffset(int offset) {
      if (offset < 0) return formatted.length;
      if (offset == 0) return 0;
      final end = offset > newValue.text.length ? newValue.text.length : offset;
      var digits = RegExp(r'[0-9]')
          .allMatches(newValue.text.substring(0, end)).length;
      if (digits == 0) return 1;
      for (var i = 0; i < formatted.length; i++) {
        if (RegExp(r'[0-9]').hasMatch(formatted[i]) && --digits == 0) {
          return i + 1;
        }
      }
      return formatted.length;
    }

    return TextEditingValue(
      text: formatted,
      selection: TextSelection(
        baseOffset: selectionOffset(newValue.selection.baseOffset),
        extentOffset: selectionOffset(newValue.selection.extentOffset),
        affinity: newValue.selection.affinity,
        isDirectional: newValue.selection.isDirectional,
      ),
    );
  }
}
