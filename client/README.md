# Frontend (Flutter)

Клиентская часть проекта **LifeOps**, написана на Flutter.

## Требования по версиям

- Flutter: `3.41.7` (stable)
- Dart: `3.11.5`

Проверить локальное окружение:

```bash
flutter --version
flutter doctor
```

## Быстрый старт

Из корня репозитория:

```bash
cd frontend
flutter pub get
flutter run
```

Запуск на конкретной платформе:

```bash
# Android (эмулятор/устройство)
flutter run -d android

# iOS (симулятор, только macOS)
flutter run -d ios
```

## Полезные команды

```bash
# Статический анализ
flutter analyze

# Тесты
flutter test

# Пересобрать локализации (если меняли .arb)
flutter gen-l10n
```

## Структура проекта

```text
frontend/
├── lib/
│   ├── main.dart                # Точка входа приложения
│   ├── core/
│   │   ├── api/                 # Базовые настройки API
│   │   ├── router/              # GoRouter-конфиг
│   │   └── widgets/             # Переиспользуемые UI-виджеты
│   ├── features/                # Фичи (страницы, виджеты, модели и сервисы)
│   └── l10n/                    # Локализации (ARB + generated)
├── assets/
│   ├── fonts/                   # Шрифты
│   └── img/                     # Изображения и логотипы
├── android/                     # Android-часть проекта
├── ios/                         # iOS-часть проекта
├── pubspec.yaml                 # Зависимости и настройки Flutter
└── analysis_options.yaml        # Правила линтера
```