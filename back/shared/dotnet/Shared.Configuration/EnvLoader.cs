namespace Shared.Configuration;

public static class EnvLoader
{
    public static void Load(string? serviceName = null)
    {
        var root = FindBackendRoot(Directory.GetCurrentDirectory())
                   ?? FindBackendRoot(AppContext.BaseDirectory);

        if (root is null)
            return;

        // Service-specific environment
        if (!string.IsNullOrWhiteSpace(serviceName))
        {
            LoadFile(Path.Combine(root, "services", serviceName, ".env"));
        }

        // Shared environment
        LoadFile(Path.Combine(root, ".env"));
    }

    private static void LoadFile(string path)
    {
        if (File.Exists(path))
        {
            DotNetEnv.Env.NoClobber().Load(path);
        }
    }

    private static string? FindBackendRoot(string path)
    {
        DirectoryInfo? directory = new(path);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "compose.yaml")) &&
                Directory.Exists(Path.Combine(directory.FullName, "shared")) &&
                Directory.Exists(Path.Combine(directory.FullName, "services")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }
}