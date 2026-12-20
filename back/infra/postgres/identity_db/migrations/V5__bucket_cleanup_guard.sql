CREATE OR REPLACE FUNCTION enforce_bucket_ownership()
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
            RAISE EXCEPTION 'Shard key cannot be changed'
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
        current_setting('lifeops.bucket_id', TRUE), ''
    )::SMALLINT;

    v_routing_epoch := NULLIF(
        current_setting('lifeops.routing_epoch', TRUE), ''
    )::BIGINT;

    IF v_transaction_bucket_id IS NULL
        OR v_routing_epoch IS NULL THEN
        RAISE EXCEPTION 'Shard transaction context is required'
            USING ERRCODE = 'PZ004';
    END IF;

    IF v_bucket_id IS DISTINCT FROM v_transaction_bucket_id THEN
        RAISE EXCEPTION 'Bucket mismatch'
            USING ERRCODE = 'PZ006';
    END IF;

    -- MIGRATION WRITE GUARD
    IF current_user = 'lifeops_shard_manager' THEN
        IF TG_OP = 'INSERT' THEN
            PERFORM 1
            FROM public.bucket_ownership
            WHERE bucket_id = v_bucket_id
              AND routing_epoch = v_routing_epoch
              AND status = 'staging'
            FOR SHARE;

            IF NOT FOUND THEN
                RAISE EXCEPTION 'Bucket is not ready for copying'
                    USING ERRCODE = 'PZ008';
            END IF;

            RETURN NEW;

        ELSIF TG_OP = 'DELETE' THEN
            PERFORM 1
            FROM public.bucket_ownership
            WHERE bucket_id = v_bucket_id
              AND routing_epoch = v_routing_epoch
              AND status = 'frozen'
            FOR SHARE;

            IF NOT FOUND THEN
                RAISE EXCEPTION 'Bucket is not ready for cleanup'
                    USING ERRCODE = 'PZ009';
            END IF;

            RETURN OLD;
        END IF;

        RAISE EXCEPTION 'Migration operation is not allowed'
            USING ERRCODE = 'PZ007';
    END IF;

    -- APPLICATION WRITE GUARD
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