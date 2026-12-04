-- PROVIDERS
CREATE TABLE IF NOT EXISTS providers (
    code VARCHAR(20) PRIMARY KEY,
    name VARCHAR(50) NOT NULL UNIQUE
);


-- GLOBAL USER ACCOUNT PROVIDERS
CREATE TABLE IF NOT EXISTS user_account_provider (
    user_id UUID NOT NULL REFERENCES user_directory(user_id) ON DELETE CASCADE,
    provider VARCHAR(20) NOT NULL REFERENCES providers(code) ON DELETE RESTRICT,
    provider_user_id VARCHAR(255) NOT NULL CHECK (length(provider_user_id) > 0),
    
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    
    PRIMARY KEY (provider, provider_user_id),
    UNIQUE (user_id, provider)
);
