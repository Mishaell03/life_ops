-- INITIAL LOCAL BUCKET OWNERSHIP
INSERT INTO bucket_ownership (
    bucket_id,
    routing_epoch,
    status
)
SELECT
    bucket,
    1,
    'active'
FROM generate_series(0, 1023) AS bucket ON CONFLICT (bucket_id) DO NOTHING;