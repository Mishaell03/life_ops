SELECT set_config('lifeops.routing_epoch', '1', TRUE);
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
