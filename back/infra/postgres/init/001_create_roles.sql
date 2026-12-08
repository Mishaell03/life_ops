\set ON_ERROR_STOP on

-- ENVIRONMENT
\getenv db_password DB_PASSWORD
\getenv shard_manager_password SHARD_MANAGER_PASSWORD

BEGIN;

-- Serialize concurrent role initialization
SELECT pg_advisory_xact_lock(7241001);

-- AUTH SERVICE
SELECT format(
   'CREATE ROLE lifeops_auth
       LOGIN
       PASSWORD %L
       NOSUPERUSER
       NOCREATEDB
       NOCREATEROLE
       NOREPLICATION
       NOBYPASSRLS',
   :'db_password'
)
WHERE NOT EXISTS (
    SELECT 1
    FROM pg_roles
    WHERE rolname = 'lifeops_auth'
)
\gexec

-- SHARD MANAGEMENT SERVICE
SELECT format(
    'CREATE ROLE lifeops_shard_manager
        LOGIN
        PASSWORD %L
        NOSUPERUSER
        NOCREATEDB
        NOCREATEROLE
        NOREPLICATION
        NOBYPASSRLS',
    :'shard_manager_password'
)
WHERE NOT EXISTS (
    SELECT 1
    FROM pg_roles
    WHERE rolname = 'lifeops_shard_manager'
)
\gexec

-- Upgrade legacy NOLOGIN role
SELECT format(
    'ALTER ROLE lifeops_shard_manager LOGIN PASSWORD %L',
    :'shard_manager_password'
)
WHERE EXISTS (
    SELECT 1
    FROM pg_roles
    WHERE rolname = 'lifeops_shard_manager'
      AND NOT rolcanlogin
)
\gexec

COMMIT;