import 'package:flutter/cupertino.dart';
import 'package:flutter/material.dart';
import 'package:flutter_avif/flutter_avif.dart';
import 'package:frontend/core/components/theme.dart';
import 'package:frontend/core/widgets/glass_widget.dart';
import 'package:frontend/l10n/app_localizations.dart';

class AppSize extends StatelessWidget {
  final Widget child;
  final double minWidth;
  final double minHeight;

  const AppSize({
    super.key,
    required this.child,
    this.minWidth = 360,
    this.minHeight = 260,
  });

  @override
  Widget build(BuildContext context) {
    final size = MediaQuery.sizeOf(context);
    if (size.width < minWidth || size.height < minHeight) {
      return AppSmallScreen();
    }

    return child;
  }
}

class AppSmallScreen extends StatelessWidget {
  const AppSmallScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;
    final height = MediaQuery.sizeOf(context).height;
    final heightScreen = height >= 400;

    return Scaffold(
      backgroundColor: AppColors.black,
      body: Stack(
        children: [
          Positioned.fill(
            child: AvifImage.asset('assets/img/login.avif', fit: BoxFit.cover),
          ),
          Center(
            child: Padding(
              padding: EdgeInsets.all(20),
              child: Stack(
                clipBehavior: Clip.none,
                children: [
                  GlassWidget(
                    height: heightScreen ? 300 : double.infinity,
                    child: Text(
                      t.smallScreen,
                      style: AppText.light_14a,
                      textAlign: TextAlign.center,
                    ),
                  ),
                  Positioned(
                    top: heightScreen ? -40 : -20,
                    right:  heightScreen ? -30 : -10,
                    child: AvifImage.asset(
                      'assets/img/login2.avif',
                      width:  heightScreen ? 100 : 50,
                      height:  heightScreen ? 100 : 50,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}
