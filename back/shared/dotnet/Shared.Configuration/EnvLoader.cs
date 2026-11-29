namespace Shared.Configuration;

public static class EnvLoader
{
    public static void Load()
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
    }
}