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
cp -n .env.example .env
flutter run -d linux
```

Configure the HTTP API and WebSocket bases independently in `client/.env`
(without trailing slashes):

```dotenv
AUTH_BASE_URL=http://localhost:5049
AUTH_BASE_WS=ws://localhost:5049
```

QR login connects to `AUTH_BASE_WS/auth/qr`; approval and other HTTP requests
use `AUTH_BASE_URL`. Include any gateway path prefix in each base. Production
addresses must use HTTPS/WSS. The application loads `.env` automatically from its
asset bundle. Only public configuration belongs here: bundled values are readable
by users. Explicit `--dart-define` values override the corresponding `.env` values.

Linux uses GPU rendering with Impeller disabled in the runner. Do not set
`LIBGL_ALWAYS_SOFTWARE=true` for normal use. `localhost` avoids the local proxy's
CIDR exclusion issue; keep it in your shell's `no_proxy`/`NO_PROXY` exclusions.

### Provider login

Telegram uses `/auth/telegram`; phone verification uses `/auth/start` and
`/auth/verify`. The current AuthService enables phone verification only in
Development with `AUTH_VERIFICATION_MODE=fixed` or `console`, not production SMS.

Yandex uses `/auth/yandex` and `/auth/yandex/callback`. Configure the backend's
`AUTH_YANDEX_REDIRECT_URL_MOBILE=lifeops://login/yandex` and register that exact
callback in Yandex OAuth. Android, iOS, macOS, Windows and Linux receive this
scheme; desktop runners register it for the current executable/user on startup.
Web uses its configured HTTPS frontend `/login/yandex` callback, not this scheme.
State and signing-key binding are retained across browser redirects; no provider
code or token is placed in application logs.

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
