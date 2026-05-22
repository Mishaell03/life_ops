-- ошибки
INSERT INTO backend_errors (code, http_status)
VALUES
    ('INVALID_CODE', 400),
    ('USER_NOT_FOUND', 404),
    ('USER_BLOCKED', 403),
    ('TOO_MANY_ATTEMPTS', 429),
    ('IP_NOT_FOUND', 404)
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
    ('IP_NOT_FOUND', 'ru', 'IP не найден')
ON CONFLICT (code, language) DO NOTHING;