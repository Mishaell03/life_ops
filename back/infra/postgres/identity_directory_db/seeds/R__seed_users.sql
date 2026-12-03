-- GLOBAL TEST USERS
INSERT INTO user_directory (
    user_id,
    public_id,
    username,
    status
)
    OVERRIDING SYSTEM VALUE
VALUES
    ('019b0000-0000-7000-8000-000000000001', 1, 'admin', 'active'),
    ('019b0000-0000-7000-8000-000000000002', 2, 'test_user', 'active'),
    ('019b0000-0000-7000-8000-000000000003', 3, 'blocked_user', 'active')
ON CONFLICT (user_id) DO NOTHING;
