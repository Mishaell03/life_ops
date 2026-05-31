INSERT INTO app_versions (
    platform,
    app_version,
    backend_version,
    is_force_update,
    dev_release_notes,
    user_release_notes
)
VALUES
    ('android', '1.0.0', '1.0.0', FALSE, 'Initial release for Android', 'Initial release for Android'),
    ('ios', '1.0.0', '1.0.0', FALSE, 'Initial release for iOS', 'Initial release for iOS'),
    ('web', '1.0.0', '1.0.0', FALSE, 'Initial release for Web', 'Initial release for Web'),
    ('windows', '1.0.0', '1.0.0', FALSE, 'Initial release for Windows', 'Initial release for Windows'),
    ('linux', '1.0.0', '1.0.0', FALSE, 'Initial release for Linux', 'Initial release for Linux'),
    ('macos', '1.0.0', '1.0.0', FALSE, 'Initial release for macOS', 'Initial release for macOS')
ON CONFLICT (platform, app_version) DO NOTHING;