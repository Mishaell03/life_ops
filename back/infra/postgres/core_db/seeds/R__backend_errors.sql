-- ошибки
INSERT INTO backend_errors (code, http_status)
VALUES
    ('INVALID_CODE', 400),
    ('USER_NOT_FOUND', 404),
    ('USER_BLOCKED', 403),
    ('TOO_MANY_ATTEMPTS', 429),
    ('IP_NOT_FOUND', 404),
    ('UNAUTHORIZED', 401),
    ('INVALID_SESSION', 401),
    ('SESSION_NOT_VERIFIED', 403),
    ('RECOVERY_KEY_ALREADY_EXISTS', 409),
    ('INVALID_BASE64', 400),
    ('RECOVERY_KEY_NOT_FOUND', 404),
    ('RECENT_SESSION', 429),
    ('DEVICE_INFO_ALREADY_FILED', 409),
    ('APP_VERSION_IS_NOT_SUPPORTED', 426),
    ('APP_VERSION_NOT_FOUND', 404),
    ('DEVICE_TRANSFER_NOT_FOUND', 404),
    ('DEVICE_QR_WS', 404), -- исправить
    ('EXPIRES_QR_WS', 408),
    ('INVALID_QR_WS', 400),
    ('INVALID_BINARY_DATA', 400),
    ('YANDEX_NO_PHONE', 400),
    ('TIMEOUT', 504),
    ('HTTP_ERROR', 502),
    ('INVALID_LOGIN', 401)
ON CONFLICT (code) DO NOTHING;

-- локализации ошибок
INSERT INTO backend_errors_localization (code, language, message)
VALUES
    ('INVALID_CODE', 'en', 'Invalid verification code'),
    ('INVALID_CODE', 'ru', 'Неверный код подтверждения'),

    ('USER_NOT_FOUND', 'en', 'User not found'),
    ('USER_NOT_FOUND', 'ru', 'Пользователь не найден'),

    ('USER_BLOCKED', 'en', 'User is blocked'),
    ('USER_BLOCKED', 'ru', 'Пользователь заблокирован'),

    ('TOO_MANY_ATTEMPTS', 'en', 'Too many attempts'),
    ('TOO_MANY_ATTEMPTS', 'ru', 'Слишком много попыток'),

    ('IP_NOT_FOUND', 'en', 'IP not found'),
    ('IP_NOT_FOUND', 'ru', 'IP не найден'),

    ('UNAUTHORIZED', 'en', 'Unauthorized'),
    ('UNAUTHORIZED', 'ru', 'Не авторизован'),

    ('INVALID_SESSION', 'en', 'Invalid session'),
    ('INVALID_SESSION', 'ru', 'Недействительная сессия'),

    ('SESSION_NOT_VERIFIED', 'en', 'Session is not verified'),
    ('SESSION_NOT_VERIFIED', 'ru', 'Сессия не подтверждена'),

    ('RECOVERY_KEY_ALREADY_EXISTS', 'en', 'Recovery key already exists'),
    ('RECOVERY_KEY_ALREADY_EXISTS', 'ru', 'Ключ восстановления уже существует'),

    ('INVALID_BASE64', 'en', 'Invalid Base64 data'),
    ('INVALID_BASE64', 'ru', 'Некорректные Base64 данные'),

    ('RECOVERY_KEY_NOT_FOUND', 'en', 'Recovery key not found'),
    ('RECOVERY_KEY_NOT_FOUND', 'ru', 'Ключ восстановления не найден'),

    ('RECENT_SESSION', 'en', 'Session was created recently. Please try again later'),
    ('RECENT_SESSION', 'ru', 'Сессия была создана недавно. Попробуйте позже'),

    ('DEVICE_INFO_ALREADY_FILED', 'en', 'Device information has already been filled'),
    ('DEVICE_INFO_ALREADY_FILED', 'ru', 'Информация об устройстве уже заполнена'),

    ('APP_VERSION_IS_NOT_SUPPORTED', 'en', 'App version is not supported'),
    ('APP_VERSION_IS_NOT_SUPPORTED', 'ru', 'Версия приложения не поддерживается'),

    ('APP_VERSION_NOT_FOUND', 'en', 'App version not found'),
    ('APP_VERSION_NOT_FOUND', 'ru', 'Версия приложения не найдена'),

    ('DEVICE_TRANSFER_NOT_FOUND', 'en', 'Device authorization via QR code was not found'),
    ('DEVICE_TRANSFER_NOT_FOUND', 'ru', 'Авторизация устройства через QR код не найдена'),

    ('DEVICE_QR_WS', 'en', 'Device QR not found'),
    ('DEVICE_QR_WS', 'ru', 'QR код устройства не найден'),

    ('EXPIRES_QR_WS', 'en', 'QR code has expired'),
    ('EXPIRES_QR_WS', 'ru', 'Срок действия QR кода истёк'),

    ('INVALID_QR_WS', 'en', 'Incorrect QR code for authorization'),
    ('INVALID_QR_WS', 'ru', 'Неверный QR-код для авторизации'),

    ('INVALID_BINARY_DATA', 'en', 'Invalid binary data'),
    ('INVALID_BINARY_DATA', 'ru', 'Некорректные бинарные данные'),

    ('YANDEX_NO_PHONE', 'en', 'Phone number not found in Yandex account'),
    ('YANDEX_NO_PHONE', 'ru', 'В аккаунте Яндекса не найден номер телефона'),

    ('TIMEOUT', 'en', 'Request timeout'),
    ('TIMEOUT', 'ru', 'Превышено время ожидания запроса'),

    ('HTTP_ERROR', 'en', 'HTTP request error'),
    ('HTTP_ERROR', 'ru', 'Ошибка HTTP-запроса'),

    ('INVALID_LOGIN', 'en', 'Invalid login'),
    ('INVALID_LOGIN', 'ru', 'Некорректный логин')
ON CONFLICT (code, language) DO NOTHING;