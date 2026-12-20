-- ${flyway:timestamp}
-- COMMON PERMISSIONS
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO lifeops_auth;

-- DATABASE SPECIFIC PERMISSIONS
DO $$
BEGIN
    CASE current_database()
        WHEN 'identity_db' THEN
            GRANT SELECT, INSERT, UPDATE, DELETE
                ON TABLE
                    public.users,
                    public.user_recovery_keys,
                    public.user_sessions
                TO lifeops_auth;

                REVOKE ALL ON TABLE public.bucket_ownership 
                FROM PUBLIC, lifeops_auth;
                
                GRANT USAGE ON SCHEMA public 
                TO lifeops_shard_manager;
                    
                GRANT SELECT, INSERT, UPDATE
                    ON TABLE public.bucket_ownership
                TO lifeops_shard_manager;

                REVOKE ALL ON FUNCTION
                    public.assert_bucket_ownership(SMALLINT, BIGINT)
                FROM PUBLIC;

                GRANT EXECUTE ON FUNCTION
                    public.assert_bucket_ownership(SMALLINT, BIGINT)
                TO lifeops_auth, lifeops_shard_manager;

            GRANT SELECT, INSERT, DELETE
                  ON TABLE
                      public.users,
                      public.user_sessions,
                      public.user_recovery_keys
                  TO lifeops_shard_manager;

        WHEN 'identity_directory_db' THEN GRANT SELECT, INSERT, UPDATE, DELETE
                ON TABLE
                    public.user_directory,
                    public.user_account_provider
                TO lifeops_auth;

            GRANT SELECT
                ON TABLE public.providers
            TO lifeops_auth;


        WHEN 'platform_db' THEN
            GRANT SELECT
            ON TABLE
                public.app_versions,
                public.backend_errors,
                public.backend_errors_localization,
                public.shard_groups,
                public.shards,
                public.shard_buckets
            TO lifeops_auth;

            GRANT USAGE ON SCHEMA public TO lifeops_shard_manager;
            GRANT SELECT, INSERT, UPDATE
                ON TABLE
                    public.shard_groups,
                    public.shards,
                    public.shard_buckets,
                    public.shard_migrations
                TO lifeops_shard_manager;

            
        WHEN 'events_db' THEN
            GRANT INSERT ON TABLE
                public.user_event_logs,
                public.server_error_logs
            TO lifeops_auth;
            

        ELSE
            RAISE EXCEPTION
                'Permissions are not configured for database: %',
                current_database();
    END CASE;
END;
$$;