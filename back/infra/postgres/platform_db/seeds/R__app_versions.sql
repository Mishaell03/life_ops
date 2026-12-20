INSERT INTO app_versions (platform,
                          app_version,
                          backend_version,
                          is_force_update,
                          dev_release_notes,
                          user_release_notes)
VALUES ('android', '0.1.0', '1.0.0', FALSE, 'Initial release for Android', 'Initial release for Android'),
       ('ios', '0.1.0', '1.0.0', FALSE, 'Initial release for iOS', 'Initial release for iOS'),
       ('web', '0.1.0', '1.0.0', FALSE, 'Initial release for Web', 'Initial release for Web'),
       ('windows', '0.1.0', '1.0.0', FALSE, 'Initial release for Windows', 'Initial release for Windows'),
       ('linux', '0.1.0', '1.0.0', FALSE, 'Initial release for Linux', 'Initial release for Linux'),
       ('macos', '0.1.0', '1.0.0', FALSE, 'Initial release for macOS',
        'Initial release for macOS') ON CONFLICT (platform, app_version) DO
UPDATE SET backend_version = EXCLUDED.backend_version,
    is_force_update = EXCLUDED.is_force_update,
    dev_release_notes = EXCLUDED.dev_release_notes,
    user_release_notes = EXCLUDED.user_release_notes;
