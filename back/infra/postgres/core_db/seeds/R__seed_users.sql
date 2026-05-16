INSERT INTO users (name, phone, telegram_id, img, is_admin, is_blocked)
VALUES
    ('Admin', '+79990000001', 1287879604, '/assets/users_avatars/user.webp', TRUE, FALSE),
    ('User', '+79990000002', 100000002, '/assets/users_avatars/user2.webp', FALSE, FALSE)
ON CONFLICT (phone) DO NOTHING;