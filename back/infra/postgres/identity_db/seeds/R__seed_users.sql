-- TEST USERS
DO $$
DECLARE
v_user RECORD;
BEGIN
FOR v_user IN
SELECT *
FROM (
     VALUES
         ('019b0000-0000-7000-8000-000000000001'::UUID, 1, 'admin', 'Admin', TRUE, FALSE),
         ('019b0000-0000-7000-8000-000000000002'::UUID, 2, 'test_user', 'Test User', FALSE, FALSE),
         ('019b0000-0000-7000-8000-000000000003'::UUID, 3, 'blocked_user', 'Blocked User', FALSE, TRUE)
     ) AS u (
             user_id,
             public_id,
             username,
             name,
             is_admin,
             is_blocked
    )
    LOOP
        PERFORM set_config(
            'lifeops.bucket_id',
            resolve_bucket(v_user.user_id)::TEXT,
            TRUE
        );

        PERFORM set_config(
            'lifeops.routing_epoch',
            '1',
            TRUE
        );

        INSERT INTO users (
            user_id,
            public_id,
            username,
            name,
            is_admin,
            is_blocked
        )
        VALUES (
           v_user.user_id,
           v_user.public_id,
           v_user.username,
           v_user.name,
           v_user.is_admin,
           v_user.is_blocked
       )
        ON CONFLICT (user_id) DO NOTHING;
    END LOOP;
END;
$$;