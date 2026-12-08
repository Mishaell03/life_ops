# Databases

LifeOps separates data by domain, not strictly one database per microservice. A logical database is not necessarily a separate physical host.

| Database | Tables / purpose |
| --- | --- |
| `identity_directory_db` | `user_directory`, `providers`, `user_account_provider` |
| `identity_db` | `users`, `user_recovery_keys`, `user_sessions`, `bucket_ownership` (per shard) |
| `platform_db` | `app_versions`, `backend_errors`, `backend_errors_localization`, `shard_groups`, `shards`, `shard_buckets`, `shard_migrations` |
| `events_db` | `user_event_logs`, `server_error_logs` |

## Identity directory

`user_directory` has a UUID primary key, globally unique public ID and username, optional paired phone hash/encrypted value, and `pending`/`active` status. The public ID identity sequence starts at 1,000,000 in the inspected schema. Phone hashes are indexed, not unique; matching hashes alone do not prove equal phone numbers. Provider mappings are unique by `(provider, provider_user_id)` and `(user_id, provider)`. The schema permits linking providers but does not implement provider authentication.

## Physical identity shard

`users` stores local user data, `user_recovery_keys` stores encrypted recovery-key material and `user_sessions` stores device/session metadata, public key, token hash, language, expiry and revocation timestamps. Dependent rows reference `users` within the same database. All three tables derive a stored `bucket_id` from the user UUID. A foreign key cannot enforce consistency across separate PostgreSQL databases; directory creation and local identity creation need a deliberate application-level workflow.

```mermaid
erDiagram
    USERS ||--o| USER_RECOVERY_KEYS : owns
    USERS ||--o{ USER_SESSIONS : owns
    SHARD_GROUPS ||--o{ SHARDS : contains
    SHARD_GROUPS ||--o{ SHARD_BUCKETS : maps
    SHARDS ||--o{ SHARD_BUCKETS : owns
    SHARD_BUCKETS ||--o{ SHARD_MIGRATIONS : history
    USER_DIRECTORY ||--o{ USER_ACCOUNT_PROVIDER : links
    PROVIDERS ||--o{ USER_ACCOUNT_PROVIDER : supports
```

Diagram shows logical relationships inside the respective databases; it does not imply cross-database FK enforcement.

## Permissions and lifecycle

`lifeops_auth` is the application role: identity/directory access, platform read access and event inserts according to the repeatable permissions script. `lifeops_shard_manager` is the administrative migration role, with topology and ownership changes plus controlled copy/cleanup operations. Administrative initialization uses separate PostgreSQL credentials. Keep runtime roles non-superuser; do not grant them unrestricted table ownership.

SQL files live under `infra/postgres/<database>/migrations/` and `seeds/`; shared grants are in `infra/postgres/shared/permissions/R__permissions.sql`. Schema migration history and development seed history are separate. Role creation must precede permission grants; Docker initialization scripts alone are insufficient for existing volumes.

Pre-alpha policy: existing migrations may be revised if affected disposable development databases are reset. Never edit applied versioned SQL in a persistent environment. Use additive versioned migrations for production upgrades. The event schema now includes two log tables and `user_event_logs.error_code`; see [logging](logging.md).
