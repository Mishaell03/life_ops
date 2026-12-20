-- GLOBAL USER DIRECTORY
CREATE TABLE IF NOT EXISTS user_directory (
    user_id UUID PRIMARY KEY,
    public_id BIGINT GENERATED ALWAYS AS IDENTITY (START WITH 1000000) UNIQUE NOT NULL,

    username VARCHAR(32) UNIQUE CHECK (username ~ '^[a-z0-9_]{5,32}$'),
    phone_hash BYTEA CHECK (octet_length(phone_hash) = 32),
    phone_enc BYTEA,

    status VARCHAR(16) NOT NULL DEFAULT 'pending' 
        CHECK (status IN (
            'pending',
            'active'
        )),

    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),

    CHECK ((phone_hash IS NULL AND phone_enc IS NULL) OR (phone_hash IS NOT NULL AND phone_enc IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS ix_user_directory_phone_hash ON user_directory(phone_hash) WHERE phone_hash IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_user_directory_username_prefix ON user_directory(username varchar_pattern_ops);
CREATE INDEX IF NOT EXISTS ix_user_directory_pending ON user_directory(created_at) WHERE status = 'pending';
