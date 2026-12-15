import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:frontend/features/login/widgets/phone_input_formatter.dart';

const _formatter = PhoneInputFormatter();

TextEditingValue _value(String text, [int? offset]) => TextEditingValue(
  text: text,
  selection: TextSelection.collapsed(offset: offset ?? text.length),
);

void main() {
  test('Formats international numbers without assuming Russia', () {
    for (final phone in [
      '+12025550123',
      '+442079460018',
      '+33612345678',
      '+4915123456789',
      '+919876543210',
      '+819012345678',
      '+5511912345678',
      '+61412345678',
      '+27821234567',
      '+77011234567',
      '+79161234567',
    ]) {
      final result = _formatter.formatEditUpdate(
        const TextEditingValue(), _value(phone),
      );
      expect(PhoneInputFormatter.normalize(result.text), phone);
      expect(PhoneInputFormatter.isValid(result.text), isTrue);
      expect(result.text, isNot(phone));
      expect(result.selection.extentOffset, result.text.length);
    }
  });

  test('Adds only the international plus and supports partial country codes', () {
    var value = const TextEditingValue();
    for (final digit in '442079460018'.split('')) {
      value = _formatter.formatEditUpdate(value, _value('${value.text}$digit'));
    }
    expect(PhoneInputFormatter.normalize(value.text), '+442079460018');
    expect(PhoneInputFormatter.isValid(value.text), isTrue);
    final prefix = _formatter.formatEditUpdate(
      const TextEditingValue(), _value('+3'),
    );
    expect(prefix.text, '+3');
    expect(PhoneInputFormatter.isValid(prefix.text), isFalse);
  });

  test('Limits input to 15 digits and rejects letters and misplaced plus', () {
    final old = _value('+123456789012345');
    for (final text in [
      '+1234567890123456', '+44abc123', '+44+123', '++44', '+0123',
    ]) {
      expect(_formatter.formatEditUpdate(old, _value(text)), old);
    }
    expect(_formatter.formatEditUpdate(old, _value('')).text, isEmpty);
    expect(PhoneInputFormatter.isValid('+999123456789'), isFalse);
    expect(PhoneInputFormatter.isValid('+1202'), isFalse);
    expect(PhoneInputFormatter.isValid('+1234567890123456'), isFalse);
  });

  test('Pasted formatting is removed for the API, not the country code', () {
    final result = _formatter.formatEditUpdate(
      const TextEditingValue(), _value('+1 (202) 555-0123'),
    );
    expect(PhoneInputFormatter.normalize(result.text), '+12025550123');
    expect(PhoneInputFormatter.isValid(result.text), isTrue);
  });

  test('Preserves selection inside the number and allows deleting a separator', () {
    final result = _formatter.formatEditUpdate(
      _value('+442079460018'), _value('+442079460018', 5),
    );
    expect(RegExp(r'[0-9]').allMatches(
      result.text.substring(0, result.selection.extentOffset),
    ).length, 4);

    final old = _value('+1 202-555-0123', 7);
    final updated = _formatter.formatEditUpdate(old, _value('+1 202555-0123', 6));
    expect(PhoneInputFormatter.normalize(updated.text), '+12025550123');
    expect(updated.selection.extentOffset, 6);
  });

  test('Does not rewrite active IME composition', () {
    final composing = TextEditingValue(
      text: '+44',
      composing: const TextRange(start: 1, end: 3),
      selection: const TextSelection.collapsed(offset: 3),
    );
    expect(_formatter.formatEditUpdate(const TextEditingValue(), composing), composing);
  });
}
