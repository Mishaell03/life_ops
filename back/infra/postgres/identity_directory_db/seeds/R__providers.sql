INSERT INTO providers (code, name)
VALUES
    ('tg', 'Telegram'),
    ('ya', 'Yandex'),
    ('qr', 'LifeOps QR-code')
ON CONFLICT (code) DO UPDATE
SET name = EXCLUDED.name;
