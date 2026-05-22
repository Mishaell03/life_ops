INSERT INTO users (user_id, name, phone_hash, phone_enc, img, is_admin, is_blocked)
VALUES
    (1000000, 'Admin', NULL, NULL, NULL, TRUE, FALSE),
    (1000001, 'Test User', NULL, NULL, NULL, FALSE, FALSE),
    (1000002, 'Blocked User', NULL, NULL, NULL, FALSE, TRUE);

INSERT INTO user_account_provider (user_id, provider, provider_user_id)
VALUES
    (1000000, 'tg', '5287879603'),
    (1000001, 'tg', '7082657369'),
    (1000002, 'tg', '9999999999')
ON CONFLICT DO NOTHING;