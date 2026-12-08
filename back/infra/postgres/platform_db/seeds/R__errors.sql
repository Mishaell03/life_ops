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

-- ERROR LOCALIZATION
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