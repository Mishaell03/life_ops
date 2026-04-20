import 'package:flutter/material.dart';

class AppColors {
  // base
  static const Color black = Color(0xFF0B0B0C);
  static const Color blackSecondary = Color(0xFF151517);

  // accent colors
  static const Color primary = Color(0xFFA3FF3F);
  static const Color accent = Color(0xFF9B6CFF);

  // text
  static const Color white = Color(0xFFFFFFFF);
  static const Color whiteSecondary = Color(0xFFA1A1AA);

  // glass / borders (с прозрачностью)
  static const Color glass = Color(0x0DFFFFFF);
  static const Color border = Color(0x14FFFFFF);
}

class AppText {
  // Montserrat
  static const bold_28 = TextStyle(
    fontSize: 28,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );
  static const bold_24 = TextStyle(
    fontSize: 24,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );
  static const regular_18 = TextStyle(
    fontSize: 18,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );

  // MontserratAlternates
  static const bold_28a = TextStyle(
    fontSize: 28,
    fontWeight: FontWeight.w400,
    fontFamily: "MontserratAlternates",
  );
  static const regular_24a = TextStyle(
    fontSize: 24,
    fontWeight: FontWeight.w400,
    fontFamily: "MontserratAlternates",
  );
  static const regular_18a = TextStyle(
    fontSize: 18,
    fontWeight: FontWeight.w400,
    fontFamily: "MontserratAlternates",
  );
  static const light_14a = TextStyle(
    fontSize: 18,
    fontWeight: FontWeight.w400,
    fontFamily: "MontserratAlternates",
  );
}
