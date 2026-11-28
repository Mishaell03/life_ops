# LifeOps Client

Cross-platform client application for LifeOps, focused on privacy, security, performance, and usability.

## Technology Stack

- **Flutter** — cross-platform user interface.
- **Dart** — application logic and state management.
- **Rust** — (future) planned cryptographic core and performance-critical components.

## Project Status

The client application is currently in pre-alpha development.

The existing application architecture and core logic are being reworked. Cryptographic operations are planned to be moved to a dedicated Rust-based core, with a focus on end-to-end encryption and post-quantum cryptography.

## Requirements

- Flutter: `3.41.7` (stable)
- Dart: `3.11.5`

Verify your local development environment:

```bash
flutter --version
flutter doctor
```

## Getting Started

From the repository root:

```bash
cd client
flutter pub get
flutter run
```

### Platform-specific launch

```bash
# Android
flutter run -d android

# iOS (macOS only)
flutter run -d ios
```

## Development Commands

```bash
# Static analysis
flutter analyze

# Run tests
flutter test

# Generate localizations
flutter gen-l10n
```

## Project Structure

```text
client/
├── lib/
│   ├── main.dart             # Application entry point
│   ├── core/
│   │   ├── api/              # API configuration
│   │   ├── router/           # Application routing
│   │   └── widgets/          # Shared UI components
│   ├── features/             # Feature-specific modules
│   └── l10n/                 # Localization resources
├── assets/
│   ├── fonts/
│   └── img/
├── android/
├── ios/
├── pubspec.yaml
└── analysis_options.yaml
```

## Planned Improvements

- Client architecture refactoring.
- Rust-based cryptographic core.
- End-to-end encrypted private communications.
- Post-quantum key exchange.
- Secure local data storage.
- Resource and energy consumption optimization.
- Extended desktop platform support.

The architecture and implementation may change during development.
