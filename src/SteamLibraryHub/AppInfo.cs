namespace SteamLibraryHub;

/// <summary>The program's version, taken from &lt;Version&gt; in SteamLibraryHub.csproj (the only place to change it).</summary>
public static class AppInfo
{
    /// <summary>"0.6.0": major.minor.patch of the assembly version.</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>User-Agent for the web requests (GOG GamesDB, Steam Store, images).</summary>
    public static string UserAgent => $"SteamLibraryHub/{Version}";
}
