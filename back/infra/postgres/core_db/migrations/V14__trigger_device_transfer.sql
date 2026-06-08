DROP TRIGGER IF EXISTS trg_device_transfer_notify ON device_transfer;

CREATE OR REPLACE FUNCTION notify_device_transfer()
RETURNS TRIGGER AS $$
BEGIN
    IF (
        OLD.user_id IS NULL
        OR OLD.salt IS NULL
        OR OLD.encrypted_master_key IS NULL
        OR OLD.nonce IS NULL
        OR OLD.tag IS NULL
       )
       AND NEW.user_id IS NOT NULL
       AND NEW.encrypted_master_key IS NOT NULL
       AND NEW.nonce IS NOT NULL
       AND NEW.tag IS NOT NULL
       THEN

        PERFORM pg_notify(
            'device_transfer',
            json_build_object(
                'type', 'DEVICE_TRANSFER_READY',
                'code', NEW.code
            )::text
        );
    END IF;

    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER trg_device_transfer_notify
AFTER UPDATE ON device_transfer
FOR EACH ROW
EXECUTE FUNCTION notify_device_transfer();