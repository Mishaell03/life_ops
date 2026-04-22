import 'package:flutter/material.dart';
import 'package:frontend/core/theme.dart';
import 'package:frontend/core/widgets/code_input_widget.dart';
import 'package:frontend/core/widgets/glass_widget.dart';
import 'package:frontend/l10n/app_localizations.dart';

class loginGlass extends StatefulWidget{
  const loginGlass({super.key});

  @override
  State<loginGlass> createState() => _loginGlass();
}

class _loginGlass extends State<loginGlass>{
  @override
  Widget build(BuildContext context) {
    final t = AppLocalizations.of(context)!;

    return Center(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(24, 60, 24, 20),
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            const SizedBox(height: 30),
            GlassWidget(
              padding: const EdgeInsets.symmetric(
                horizontal: 24,
                vertical: 24,
              ),
              child: Column(
                children: [
                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      Text(
                        t.appTitle,
                        style: Theme.of(context).textTheme.displayLarge,
                      ),
                      const SizedBox(width: 5),
                      Container(
                        decoration: BoxDecoration(
                          color: AppColors.whiteSecondary.withOpacity(
                            0.4,
                          ),
                          borderRadius: BorderRadius.circular(10),
                        ),
                        alignment: Alignment.center,
                        height: 33,
                        width: 33,
                        child: Text('ID', style: AppText.bold_19),
                      ),
                    ],
                  ),
                  const SizedBox(height: 35),
                  Text(
                    t.loginWelcomeTelegramText,
                    style: AppText.medium_18a.copyWith(
                      color: AppColors.white,
                    ),
                  ),
                  const SizedBox(height: 20),
                  TextButton(
                    onPressed: () {},
                    style: ButtonStyle(
                      padding: WidgetStatePropertyAll(
                        EdgeInsets.symmetric(vertical: 13, horizontal: 5),
                      ),
                      side: WidgetStatePropertyAll(
                        BorderSide(
                          color: AppColors.whiteSecondary,
                          width: 1,
                        ),
                      ),
                      shape: MaterialStatePropertyAll(
                        RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(10),
                        ),
                      ),
                    ),
                    child: Row(
                      mainAxisAlignment: MainAxisAlignment.center,
                      children: [
                        Icon(
                          Icons.telegram,
                          color: AppColors.white,
                          size: 28,
                        ),
                        const SizedBox(width: 10),
                        Text(
                          t.loginWithTelegram,
                          style: AppText.medium_19a.copyWith(
                            color: AppColors.white,
                          ),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 20),
                  Row(
                    children: [
                      Expanded(
                        child: Divider(
                          color: AppColors.whiteSecondary,
                          thickness: 1,
                        ),
                      ),
                      Padding(
                        padding: EdgeInsets.symmetric(horizontal: 10),
                        child: Text(t.loginInputCode),
                      ),
                      Expanded(
                        child: Divider(
                          color: AppColors.whiteSecondary,
                          thickness: 1,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 20),
                  OtpCodeInput(
                    borderColor: AppColors.white,
                    focusedBorderColor: AppColors.primary,
                  ),
                  TextButton(
                    onPressed: () {},
                    style: ButtonStyle(
                      padding: WidgetStatePropertyAll(
                        EdgeInsets.symmetric(vertical: 13, horizontal: 5),
                      ),
                      side: WidgetStatePropertyAll(
                        BorderSide(color: AppColors.primary, width: 2.3),
                      ),
                      shape: MaterialStatePropertyAll(
                        RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(10),
                        ),
                      ),
                    ),
                    child: Row(
                      mainAxisAlignment: MainAxisAlignment.center,
                      children: [
                        const SizedBox(width: 10),
                        Text(
                          t.loginConfirm,
                          style: AppText.medium_18a.copyWith(
                            color: AppColors.primary,
                          ),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 30),
                  Row(
                    children: [
                      Expanded(
                        child: Divider(
                          color: AppColors.whiteSecondary.withOpacity(
                            0.7,
                          ),
                          thickness: 1,
                        ),
                      ),
                      Padding(
                        padding: EdgeInsets.symmetric(horizontal: 10),
                        child: Text(
                          t.logiWithHelp,
                          style: AppText.light_14a.copyWith(
                            color: AppColors.white.withOpacity(0.8),
                          ),
                        ),
                      ),
                      Expanded(
                        child: Divider(
                          color: AppColors.whiteSecondary.withOpacity(
                            0.7,
                          ),
                          thickness: 1,
                        ),
                      ),
                    ],
                  ),

                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      IconButton(
                        onPressed: () {},
                        icon: ClipRRect(
                          borderRadius: BorderRadius.circular(13),
                          child: Image.asset(
                            'assets/img/logo/vk.avif',
                            width: 40,
                          ),
                        ),
                      ),
                      const SizedBox(width: 5),
                      IconButton(
                        onPressed: () {},
                        icon: ClipRRect(
                          borderRadius: BorderRadius.circular(13),
                          child: Image.asset(
                            'assets/img/logo/gmail.avif',
                            height: 55,
                          ),
                        ),
                      ),
                      const SizedBox(width: 5),
                      IconButton(
                        onPressed: () {},
                        icon: ClipRRect(
                          borderRadius: BorderRadius.circular(13),
                          child: Image.asset(
                            'assets/img/logo/yandex.avif',
                            width: 40,
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}