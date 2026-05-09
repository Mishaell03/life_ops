import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:frontend/core/components/scroll.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/features/login/widgets/glass_container.dart';

class LoginPage extends StatefulWidget {
  const LoginPage({super.key});

  @override
  State<LoginPage> createState() => _LoginPage();
}

class _LoginPage extends State<LoginPage> {
  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: Stack(
        children: [
          // Фон
          Positioned.fill(
            child: ColorFiltered(
              colorFilter: ColorFilter.mode(
                AppColors.black.withValues(alpha: 0.3),
                BlendMode.darken,
              ),
              child: AvifImage.asset(
                'assets/img/login.avif',
                fit: BoxFit.cover,
              ),
            ),
          ),

          AppVerticalScroll(
              child: LoginGlass()
          ),
        ],
      ),
    );
  }
}
