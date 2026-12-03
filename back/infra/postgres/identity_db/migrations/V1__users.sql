-- BUCKET RESOLVER
CREATE FUNCTION resolve_bucket(p_user_id UUID)
    RETURNS SMALLINT
    LANGUAGE SQL
    IMMUTABLE
STRICT
PARALLEL SAFE
AS $$
SELECT (
    (
        get_byte(hash, 2) * 256
       + get_byte(hash, 3)
    ) % 1024
    )::SMALLINT
FROM (
        SELECT sha256(
            replace(p_user_id::TEXT, '-', '')::BYTEA
        ) AS hash
    ) AS hashed;
$$;

-- USERS 
CREATE TABLE IF NOT EXISTS users (
    user_id UUID PRIMARY KEY REFERENCES users(user_id) ON DELETE CASCADE,
    bucket_id SMALLINT GENERATED ALWAYS AS (resolve_bucket(user_id)) STORED NOT NULL,
    public_id BIGINT UNIQUE NOT NULL,

    username VARCHAR(32) UNIQUE,
    name VARCHAR(64),

    phone_enc BYTEA,
    img VARCHAR(512),

    is_admin BOOLEAN NOT NULL DEFAULT FALSE,
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,

    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),

    CHECK (username ~ '^[a-z0-9_]{5,32}$')
);

CREATE INDEX IF NOT EXISTS ix_users_bucket_id ON users(bucket_id);
CREATE INDEX IF NOT EXISTS idx_users_username_prefix ON users (username varchar_pattern_ops);


-- RECOVERY KEYS
CREATE TABLE IF NOT EXISTS user_recovery_keys (
    user_id UUID PRIMARY KEY REFERENCES users(user_id) ON DELETE CASCADE,
    bucket_id SMALLINT GENERATED ALWAYS AS (resolve_bucket(user_id)) STORED NOT NULL,
    salt BYTEA NOT NULL,
    encrypted_master_key BYTEA NOT NULL,
    nonce BYTEA NOT NULL,
    tag BYTEA NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS ix_user_recovery_keys_bucket_id ON user_recovery_keys(bucket_id);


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
