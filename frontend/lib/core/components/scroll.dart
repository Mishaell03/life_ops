import 'package:flutter/material.dart';

class AppVerticalScroll extends StatelessWidget {
  final Widget child;

  const AppVerticalScroll({super.key, required this.child});

  @override
  Widget build(BuildContext context) {
    return SafeArea(
      child: LayoutBuilder(
        builder: (context, constrains) {
          return SingleChildScrollView(
            padding: EdgeInsets.all(24),
            keyboardDismissBehavior: ScrollViewKeyboardDismissBehavior.onDrag,
            child: ConstrainedBox(
              constraints: BoxConstraints(minHeight: constrains.maxHeight - 48),
              child: Center(child: child),
            ),
          );
        },
      ),
    );
  }
}
