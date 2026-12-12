-- COMMON ERROR CODES
INSERT INTO public.backend_errors (code, http_status)
VALUES
    ('BAD_REQUEST', 400),
    ('UNAUTHORIZED', 401),
    ('FORBIDDEN', 403),
    ('NOT_FOUND', 404),
    ('CONFLICT', 409),
    ('VALIDATION_ERROR', 422),
    ('TOO_MANY_REQUESTS', 429),
    ('INTERNAL_ERROR', 500),
    ('SERVICE_UNAVAILABLE', 503)
    ON CONFLICT (code) DO UPDATE
SET http_status = EXCLUDED.http_status;

INSERT INTO public.backend_errors_localization
(code, language, message)
VALUES
    ('BAD_REQUEST', 'en', 'Invalid request'),
    ('BAD_REQUEST', 'ru', 'Некорректный запрос'),

    ('UNAUTHORIZED', 'en', 'Authentication required'),
    ('UNAUTHORIZED', 'ru', 'Необходима авторизация'),

    ('FORBIDDEN', 'en', 'Access denied'),
    ('FORBIDDEN', 'ru', 'Доступ запрещён'),

    ('NOT_FOUND', 'en', 'Resource not found'),
    ('NOT_FOUND', 'ru', 'Ресурс не найден'),

    ('CONFLICT', 'en', 'Resource conflict'),
    ('CONFLICT', 'ru', 'Конфликт данных'),

    ('VALIDATION_ERROR', 'en', 'Validation failed'),
    ('VALIDATION_ERROR', 'ru', 'Ошибка проверки данных'),

    ('TOO_MANY_REQUESTS', 'en', 'Too many requests'),
    ('TOO_MANY_REQUESTS', 'ru', 'Слишком много запросов'),

    ('INTERNAL_ERROR', 'en', 'Internal server error'),
    ('INTERNAL_ERROR', 'ru', 'Внутренняя ошибка сервера'),

    ('SERVICE_UNAVAILABLE', 'en', 'Service unavailable'),
    ('SERVICE_UNAVAILABLE', 'ru', 'Сервис временно недоступен')
ON CONFLICT (code, language) DO UPDATE
SET message = EXCLUDED.message;


-- AUTHENTICATION ERROR CODES
INSERT INTO public.backend_errors (code, http_status)
VALUES
    ('AUTH_INVALID_DPOP_PROOF', 400),
    ('AUTH_INVALID_CODE', 400),
    ('AUTH_CODE_EXPIRED', 400),
    ('AUTH_ATTEMPTS_EXCEEDED', 429),
    ('AUTH_PHONE_ALREADY_EXISTS', 409),
    ('AUTH_USER_NOT_FOUND', 404),
    ('AUTH_REGISTRATION_INCOMPLETE', 409),
    ('AUTH_USER_BLOCKED', 403),
    ('AUTH_INVALID_REFRESH_TOKEN', 401),
    ('RECOVERY_KEY_ALREADY_EXISTS', 409)
    ON CONFLICT (code) DO UPDATE
SET http_status = EXCLUDED.http_status;

INSERT INTO public.backend_errors_localization
(code, language, message)
VALUES
    ('AUTH_INVALID_DPOP_PROOF', 'en', 'Invalid device proof'),
    ('AUTH_INVALID_DPOP_PROOF', 'ru', 'Недействительное подтверждение устройства'),

    ('AUTH_INVALID_CODE', 'en', 'Invalid verification code'),
    ('AUTH_INVALID_CODE', 'ru', 'Неверный код подтверждения'),

    ('AUTH_CODE_EXPIRED', 'en', 'Verification code expired'),
    ('AUTH_CODE_EXPIRED', 'ru', 'Срок действия кода истёк'),

    ('AUTH_ATTEMPTS_EXCEEDED', 'en', 'Verification attempts exceeded'),
    ('AUTH_ATTEMPTS_EXCEEDED', 'ru', 'Превышено количество попыток'),

    ('AUTH_PHONE_ALREADY_EXISTS', 'en', 'Phone number is already registered'),
    ('AUTH_PHONE_ALREADY_EXISTS', 'ru', 'Номер телефона уже зарегистрирован'),

    ('AUTH_USER_NOT_FOUND', 'en', 'User not found'),
    ('AUTH_USER_NOT_FOUND', 'ru', 'Пользователь не найден'),

    ('AUTH_REGISTRATION_INCOMPLETE', 'en', 'Registration is incomplete'),
    ('AUTH_REGISTRATION_INCOMPLETE', 'ru', 'Регистрация не завершена'),

    ('AUTH_USER_BLOCKED', 'en', 'User account is blocked'),
    ('AUTH_USER_BLOCKED', 'ru', 'Аккаунт заблокирован'),

    ('AUTH_INVALID_REFRESH_TOKEN', 'en', 'Invalid refresh token'),
    ('AUTH_INVALID_REFRESH_TOKEN', 'ru', 'Недействительный токен обновления'),

    ('RECOVERY_KEY_ALREADY_EXISTS', 'en', 'Recovery key already exists'),
    ('RECOVERY_KEY_ALREADY_EXISTS', 'ru', 'Ключ восстановления уже существует')
ON CONFLICT (code, language) DO UPDATE SET message = EXCLUDED.message;