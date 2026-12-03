INSERT INTO users (
    user_id,
    public_id,
    username,
    name,
    is_admin,
    is_blocked
)
VALUES
    ('019b0000-0000-7000-8000-000000000001', 1, 'admin', 'Admin', TRUE, FALSE),
    ('019b0000-0000-7000-8000-000000000002', 2, 'test_user', 'Test User', FALSE, FALSE),
    ('019b0000-0000-7000-8000-000000000003', 3, 'blocked_user', 'Blocked User', FALSE, TRUE)
ON CONFLICT (user_id) DO NOTHING;


INSERT INTO user_account_provider (
    user_id,
    provider,
    provider_user_id
)
VALUES
    ('019b0000-0000-7000-8000-000000000001','tg','5287879603'),
    ('019b0000-0000-7000-8000-000000000002','tg','7082657369'),
    ('019b0000-0000-7000-8000-000000000003','tg','9999999999')
ON CONFLICT (provider, provider_user_id) DO NOTHING;