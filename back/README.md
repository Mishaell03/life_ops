# Life Ops Backend

Backend для `Life Ops`: FastAPI, PostgreSQL, базовая структура API и Telegram-бот для привязки аккаунта и специальных уведомлений.

## Важно

Файла `.env` в проекте нет.
Переменные окружения нужно создавать локально у себя вручную и вписывать свои настройки.
Список необходимых данных предоставлен в файле .env_example

## Установка

Установить зависимости:

```bash
pip install -r requirements.txt
```

## Подготовка базы

Создать БД и таблицы:

```bash
python3 create_db.py
```

Создать БД и заполнить сидами:

```bash
python3 create_db.py seed
```

Полностью пересоздать таблицы и заново заполнить сидами:

```bash
python3 create_db.py fresh seed
```

## Запуск backend

Запуск API из корня проекта:

```bash
python3 main.py
```

Swagger:

```text
http://127.0.0.1:8000/docs
```

## Запуск бота

Если нужен Telegram-бот:

```bash
python3 bot.py
```

## Структура проекта

- `app/` — основной код проекта.
- `app/api/` — API-слой: роуты, зависимости, общий роутер.
- `app/api/routes/` — маршруты по сущностям.
- `app/schemas/` — схемы запросов и ответов.
- `app/db/` — модели БД, подключение к PostgreSQL, инициализация и сиды.
- `app/core/` — конфиг и общие настройки.
- `app/bot/` — логика Telegram-бота.
- `main.py` — запуск FastAPI из корня.
- `bot.py` — запуск Telegram-бота из корня.
- `create_db.py` — создание БД, таблиц и запуск сидов.
- `requirements.txt` — Python-зависимости.
