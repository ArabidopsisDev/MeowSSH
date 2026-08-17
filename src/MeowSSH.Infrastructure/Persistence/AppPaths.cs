namespace MeowSSH.Infrastructure.Persistence;

public sealed class AppPaths
{
    public AppPaths(string? dataDirectory = null)
    {
        DataDirectory = dataDirectory ?? GetDefaultDataDirectory();
        ProfilesFile = Path.Combine(DataDirectory, "profiles.json");
        KnownHostsFile = Path.Combine(DataDirectory, "known-hosts.json");
        SettingsFile = Path.Combine(DataDirectory, "settings.json");
    }

    public string DataDirectory { get; }

    public string ProfilesFile { get; }

    public string KnownHostsFile { get; }

    public string SettingsFile { get; }

    public void EnsureCreated() => Directory.CreateDirectory(DataDirectory);

    private static string GetDefaultDataDirectory()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", "MeowSSH");
        }

        if (OperatingSystem.IsLinux())
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (!string.IsNullOrWhiteSpace(xdg))
            {
                return Path.Combine(xdg, "meowssh");
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".local", "share", "meowssh");
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MeowSSH");
    }
}
