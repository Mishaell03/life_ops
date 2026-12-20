import 'package:flutter/material.dart';

class AppColors {
  // base
  static const Color black = Color(0xFF0B0B0C);
  static const Color blackSecondary = Color(0xFF151517);

  // accent colors
  static const Color primary = Color(0xFFA3FF3F);
  static const Color accent = Color(0xFF9B6CFF);
  static const Color accentLight = Color(0xFFD8C8FF);
  static const Color error = Color(0xFFFD1D4A);

  // text
  static const Color white = Color(0xFFFFFFFF);
  static const Color whiteSecondary = Color(0xFFA1A1AA);

  // glass / borders (с прозрачностью)
  static const Color glass = Color(0x0DFFFFFF);
  static const Color border = Color(0x14FFFFFF);
  static const Color transparent = Colors.transparent;
}

class AppText {
  // ==== Montserrat ====

  // bold
  static const bold_30 = TextStyle(
    fontSize: 30,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );
  static const bold_24 = TextStyle(
    fontSize: 24,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );
  static const bold_19 = TextStyle(
    fontSize: 19,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );

  // reg
  static const regular_18 = TextStyle(
    fontSize: 18,
    fontWeight: FontWeight.w700,
    fontFamily: "Montserrat",
  );




  // ==== MontserratAlternates ====

  //bold
  static const bold_28a = TextStyle(
    fontSize: 28,
    fontWeight: FontWeight.w400,
    fontFamily: "MontserratAlternates",
  );

  // reg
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

  // med
  static const medium_24a = TextStyle(
    fontSize: 24,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );
  static const medium_20a = TextStyle(
    fontSize: 24,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );
  static const medium_19a = TextStyle(
    fontSize: 19,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );
  static const medium_18a = TextStyle(
    fontSize: 18,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );
  static const medium_15a = TextStyle(
    fontSize: 15,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );
  static const medium_14a = TextStyle(
    fontSize: 14,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );
  static const medium_12a = TextStyle(
    fontSize: 12,
    fontWeight: FontWeight.w500,
    fontFamily: "MontserratAlternates",
  );

  // lig
  static const light_14a = TextStyle(
    fontSize: 14,
    fontWeight: FontWeight.w400,
    fontFamily: "MontserratAlternates",
  );
}
