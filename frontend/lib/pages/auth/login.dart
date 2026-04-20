import 'package:flutter/material.dart';
import 'package:frontend/components/widgets/glass_widget.dart';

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
            child: Padding(
              padding: EdgeInsets.symmetric(vertical: 70, horizontal: 24),
              child: Image.asset('assets/img/login.webp', fit: BoxFit.fitHeight),
            ),
          ),
          Center(
            child: GlassWidget(
              height: 300,
              width: 200,
              child: Text('Раздел находится в разработке'),
            ),
          ),
        ],
      ),
    );
  }
}
