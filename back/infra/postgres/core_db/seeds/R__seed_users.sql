INSERT INTO users (name, phone, img, is_admin, is_blocked)
VALUES
    ('Admin', '+79990000001', '/assets/users_avatars/user.webp', TRUE, FALSE),
    ('User', '+79990000002', '/assets/users_avatars/user2.webp', FALSE, FALSE)
ON CONFLICT (phone) DO NOTHING;

INSERT INTO user_account_proveder (user_id, provider, provider_user_id) 
VALUES
    (1, 'tg', 5287879603),
    (2, 'tg', 7082657369)
ON CONFLICT (provider, provider_user_id) DO NOTHING;