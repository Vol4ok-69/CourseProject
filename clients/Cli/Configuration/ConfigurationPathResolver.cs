
namespace NetScope.Cli.Configuration;

public static class ConfigurationPathResolver
{
    public static string GetConfigurationFilePath()
    {
        if (OperatingSystem.IsWindows())
        {
            var appDataPath = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData);

            return Path.Combine(appDataPath, "NetScope", "config.json");
        }

        if (OperatingSystem.IsMacOS())
        {
            var userProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            return Path.Combine(
                userProfilePath,
                "Library",
                "Application Support",
                "NetScope",
                "config.json");
        }

        var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");

        if (string.IsNullOrWhiteSpace(configHome))
        {
            var userProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            configHome = Path.Combine(userProfilePath, ".config");
        }

        return Path.Combine(configHome, "netscope", "config.json");
    }
}
