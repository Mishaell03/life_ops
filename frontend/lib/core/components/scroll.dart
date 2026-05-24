import 'package:flutter/material.dart';

class AppVerticalScroll extends StatelessWidget {
  final Widget child;
  final double padding;
  final ScrollController? controller;
  final bool scrollbar;
  final bool overscroll;

  const AppVerticalScroll({
    super.key,
    required this.child,
    this.padding = 24,
    this.controller,
    this.scrollbar = true,
    this.overscroll = true,
  });

  @override
  Widget build(BuildContext context) {
    return ScrollConfiguration(
      behavior: const ScrollBehavior().copyWith(
        scrollbars: scrollbar,
        overscroll: overscroll,
      ),
      child: SafeArea(
        child: LayoutBuilder(
          builder: (context, constrains) {
            return SingleChildScrollView(
              controller: controller,
              padding: EdgeInsets.all(padding),
              keyboardDismissBehavior:
              ScrollViewKeyboardDismissBehavior.onDrag,
              child: ConstrainedBox(
                constraints: BoxConstraints(
                  minHeight: constrains.maxHeight - 48,
                ),
                child: Center(
                  child: child,
                ),
              ),
            );
          },
        ),
      ),
    );
  }
}
