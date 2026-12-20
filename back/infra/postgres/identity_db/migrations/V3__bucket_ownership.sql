-- LOCAL BUCKET OWNERSHIP
CREATE TABLE IF NOT EXISTS bucket_ownership (
    bucket_id SMALLINT PRIMARY KEY
        CHECK (bucket_id BETWEEN 0 AND 1023),

    routing_epoch BIGINT NOT NULL
        CHECK (routing_epoch > 0),

    status VARCHAR(16) NOT NULL
        CHECK (status IN (
            'active',
            'frozen',
            'staging',
            'retired'
        )),

    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);


-- BUCKET OWNERSHIP VALIDATION
CREATE FUNCTION assert_bucket_ownership(
    p_bucket_id SMALLINT,
    p_routing_epoch BIGINT
)
RETURNS VOID
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, public, pg_temp
AS $$
DECLARE
    v_epoch BIGINT;
    v_status VARCHAR(16);
BEGIN
    SELECT routing_epoch, status
    INTO v_epoch, v_status
    FROM public.bucket_ownership
    WHERE bucket_id = p_bucket_id
    FOR SHARE;

    IF NOT FOUND THEN
        RAISE EXCEPTION
            'Bucket % is not owned by this shard', p_bucket_id
            USING ERRCODE = 'PZ001';
    END IF;

    IF v_status <> 'active' THEN
        RAISE EXCEPTION
            'Bucket % is not active', p_bucket_id
            USING ERRCODE = 'PZ002';
    END IF;

    IF p_routing_epoch IS DISTINCT FROM v_epoch THEN
        RAISE EXCEPTION
            'Routing epoch mismatch for bucket %', p_bucket_id
            USING ERRCODE = 'PZ003';
    END IF;
END;
$$;


-- SHARD WRITE GUARD
CREATE FUNCTION enforce_bucket_ownership()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = pg_catalog, public, pg_temp
AS $$
DECLARE
    v_user_id UUID;
    v_bucket_id SMALLINT;

    v_transaction_bucket_id SMALLINT;
    v_routing_epoch BIGINT;
BEGIN
    IF TG_OP = 'UPDATE' THEN
        IF NEW.user_id IS DISTINCT FROM OLD.user_id THEN
            RAISE EXCEPTION
                'Shard key cannot be changed'
                USING ERRCODE = 'PZ005';
        END IF;
    END IF;

    IF TG_OP = 'DELETE' THEN
        v_user_id := OLD.user_id;
    ELSE
        v_user_id := NEW.user_id;
    END IF;

    v_bucket_id := public.resolve_bucket(v_user_id);

    v_transaction_bucket_id := NULLIF(
        current_setting('lifeops.bucket_id', TRUE),
        ''
    )::SMALLINT;

    v_routing_epoch := NULLIF(
        current_setting('lifeops.routing_epoch', TRUE),
        ''
    )::BIGINT;

    IF v_transaction_bucket_id IS NULL
        OR v_routing_epoch IS NULL THEN
        RAISE EXCEPTION
            'Shard transaction context is required'
            USING ERRCODE = 'PZ004';
    END IF;

    IF v_bucket_id IS DISTINCT FROM v_transaction_bucket_id THEN
        RAISE EXCEPTION
            'Bucket mismatch: transaction bucket %, row bucket %',
            v_transaction_bucket_id,
            v_bucket_id
            USING ERRCODE = 'PZ006';
    END IF;

    PERFORM public.assert_bucket_ownership(
        v_bucket_id,
        v_routing_epoch
    );

    IF TG_OP = 'DELETE' THEN
        RETURN OLD;
    END IF;

    RETURN NEW;
END;
$$;


-- USERS WRITE GUARD
CREATE TRIGGER trg_users_bucket_guard
BEFORE INSERT OR UPDATE OR DELETE ON users
FOR EACH ROW
EXECUTE FUNCTION enforce_bucket_ownership();


-- USER RECOVERY KEYS WRITE GUARD
CREATE TRIGGER trg_user_recovery_keys_bucket_guard
BEFORE INSERT OR UPDATE OR DELETE ON user_recovery_keys
FOR EACH ROW
EXECUTE FUNCTION enforce_bucket_ownership();


-- USER SESSIONS WRITE GUARD
CREATE TRIGGER trg_user_sessions_bucket_guard
BEFORE INSERT OR UPDATE OR DELETE ON user_sessions
FOR EACH ROW
EXECUTE FUNCTION enforce_bucket_ownership();
