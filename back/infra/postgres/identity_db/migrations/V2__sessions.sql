-- USER SESSIONS
CREATE TABLE IF NOT EXISTS user_sessions (
    id UUID PRIMARY KEY,
    device_id VARCHAR(255) NOT NULL,
    user_id UUID NOT NULL REFERENCES users(user_id) ON DELETE CASCADE,
    bucket_id SMALLINT GENERATED ALWAYS AS (resolve_bucket(user_id)) STORED NOT NULL,

    public_key TEXT,
    auth_key_thumbprint BYTEA NOT NULL CHECK (octet_length(auth_key_thumbprint) = 32),
    refresh_token_hash BYTEA UNIQUE CHECK (octet_length(refresh_token_hash) = 32),

    ip_address INET,
    language VARCHAR(32) NOT NULL,
    provider VARCHAR(20) NOT NULL,
    app_version VARCHAR(32),
    device_name VARCHAR(32),
    platform VARCHAR(32),
    is_verified BOOLEAN NOT NULL DEFAULT FALSE,

    last_active_at TIMESTAMPTZ,
    token_rotated_at TIMESTAMPTZ,
    expires_at TIMESTAMPTZ NOT NULL,
    revoked_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
    );

CREATE INDEX IF NOT EXISTS ix_user_sessions_user_id ON user_sessions(user_id);
CREATE INDEX IF NOT EXISTS ix_user_sessions_bucket_id ON user_sessions(bucket_id);
CREATE INDEX IF NOT EXISTS ix_user_sessions_device_id ON user_sessions(device_id);
CREATE INDEX IF NOT EXISTS ix_user_sessions_expires_at ON user_sessions(expires_at);
CREATE INDEX IF NOT EXISTS ix_user_sessions_active_user ON user_sessions(user_id, created_at DESC) WHERE revoked_at IS NULL AND is_verified = TRUE;
