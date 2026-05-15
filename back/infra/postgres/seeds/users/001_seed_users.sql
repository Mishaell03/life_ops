INSERT INTO users (name, phone, telegram_id, img, is_admin, is_blocked)
VALUES
    ('Admin', '+79990000001', 1287879604, '/assets/users_avatars/user.webp', TRUE, FALSE),
    ('User', '+79990000002', 100000002, '/assets/users_avatars/user2.webp', FALSE, FALSE)
ON CONFLICT (phone) DO NOTHING;

INSERT INTO registration_sessions (
    device_id,
    user_id,
    public_key,
    session,
    code,
    expires_at
)
SELECT
    seed.device_id,
    users.user_id,
    seed.public_key,
    seed.session,
    seed.code,
    NOW() + INTERVAL '1 hour'
FROM (
    VALUES
        ('device-admin-001', '+79990000001', 'admin-public-key', 'admin-session-token', '1111'),
        ('device-user-001', '+79990000002', 'user-public-key', 'user-session-token', '2222')
) AS seed(device_id, phone, public_key, session, code)
JOIN users ON users.phone = seed.phone
ON CONFLICT (device_id) DO NOTHING;
