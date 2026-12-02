-- USERS 
CREATE TABLE IF NOT EXISTS users (
    user_id UUID PRIMARY KEY REFERENCES users(user_id) ON DELETE CASCADE,
    public_id BIGINT GENERATED ALWAYS AS IDENTITY (START WITH 1000000) UNIQUE NOT NULL,

    username VARCHAR(32) UNIQUE,
    name VARCHAR(64),

    phone_hash BYTEA CHECK (octet_length(phone_hash) = 32),
    phone_enc BYTEA,
    img VARCHAR(512),

    is_admin BOOLEAN NOT NULL DEFAULT FALSE,
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,

    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),

    CHECK (username ~ '^[a-z0-9_]{5,32}$'),
    CHECK ((phone_hash IS NULL AND phone_enc IS NULL) OR (phone_hash IS NOT NULL AND phone_enc IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS idx_users_phone_hash ON users (phone_hash) WHERE phone_hash IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_users_username_prefix ON users (username varchar_pattern_ops);


-- RECOVERY KEYS
CREATE TABLE IF NOT EXISTS user_recovery_keys (
    user_id UUID PRIMARY KEY REFERENCES users(user_id) ON DELETE CASCADE,
    salt BYTEA NOT NULL,
    encrypted_master_key BYTEA NOT NULL,
    nonce BYTEA NOT NULL,
    tag BYTEA NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);


-- USER`S TRIGGER 
CREATE OR REPLACE FUNCTION set_users_updated_at()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = NOW();
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_users_updated_at ON users;
CREATE TRIGGER trg_users_updated_at
BEFORE UPDATE ON users
FOR EACH ROW
EXECUTE FUNCTION set_users_updated_at();
