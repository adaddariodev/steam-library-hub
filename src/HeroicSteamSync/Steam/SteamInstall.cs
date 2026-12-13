using HeroicSteamSync;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace HeroicSteamSync.Steam;

public sealed record SteamUser(string AccountId, string UserDataDir)
{
    public string ConfigDir => Path.Combine(UserDataDir, "config");
    public string ShortcutsPath => Path.Combine(ConfigDir, "shortcuts.vdf");
    public string GridDir => Path.Combine(ConfigDir, "grid");
    public string CollectionsPath => Path.Combine(ConfigDir, "cloudstorage", "cloud-storage-namespace-1.json");
    /// <summary>Steam Notes files (Steam's notes app, id 2371090).</summary>
    public string NotesDir => Path.Combine(UserDataDir, SteamNotes.NotesAppFolder, "remote");
}

/// <summary>Finds Steam, its users, and starts/stops the client. Logic follows BoilR (steam/utils.rs, steam/restarter.rs).</summary>
public sealed class SteamInstall
{
    private const long SteamId64Base = 76561197960265728;
    public string RootDir { get; }

    public SteamInstall(string rootDir) { RootDir = rootDir; }

    public string SteamExe => Path.Combine(RootDir, OperatingSystem.IsWindows() ? "steam.exe" : "steam");

    public static SteamInstall Locate(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath)) return new SteamInstall(overridePath);
        if (OperatingSystem.IsWindows())
        {
            var fromRegistry = ReadSteamPathFromRegistry();
            if (fromRegistry is not null && Directory.Exists(fromRegistry)) return new SteamInstall(fromRegistry);
            var pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)";
            return new SteamInstall(Path.Combine(pf86, "Steam"));
        }
        var home = Environment.GetEnvironmentVariable("HOME") ?? "";
        return new SteamInstall(Path.Combine(home, ".steam", "steam"));
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadSteamPathFromRegistry()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        var value = key?.GetValue("SteamPath") as string;
        return value?.Replace('/', Path.DirectorySeparatorChar);
    }

    /// <summary>All Steam users with a userdata folder (folder "0" is not a user).</summary>
    public List<SteamUser> Users()
    {
        var userdata = Path.Combine(RootDir, "userdata");
        if (!Directory.Exists(userdata))
            throw new DirectoryNotFoundException($"Steam userdata folder not found at {userdata}. Use --steam-path.");
        return Directory.GetDirectories(userdata)
            .Select(d => new SteamUser(Path.GetFileName(d), d))
            .Where(u => u.AccountId != "0" && u.AccountId.All(char.IsDigit))
            .ToList();
    }

    /// <summary>The account last signed in, from config/loginusers.vdf ("MostRecent" "1").</summary>
    public string? MostRecentAccountId()
    {
        var path = Path.Combine(RootDir, "config", "loginusers.vdf");
        if (!File.Exists(path)) return null;
        var text = File.ReadAllText(path);
        foreach (Match m in Regex.Matches(text, "\"(7656\\d{13})\"\\s*\\{(?<body>[^{}]*)\\}"))
        {
            var body = m.Groups["body"].Value;
            if (Regex.IsMatch(body, "\"MostRecent\"\\s*\"1\"", RegexOptions.IgnoreCase))
                return (long.Parse(m.Groups[1].Value) - SteamId64Base).ToString();
        }
        return null;
    }

    public SteamUser SelectUser(string? requested)
    {
        var users = Users();
        if (users.Count == 0) throw new InvalidOperationException("No Steam users found. Sign in to Steam once first.");
        if (requested is not null)
            return users.FirstOrDefault(u => u.AccountId == requested)
                ?? throw new InvalidOperationException($"Steam user {requested} not found. Found: {string.Join(", ", users.Select(u => u.AccountId))}");
        if (users.Count == 1) return users[0];
        var recent = MostRecentAccountId();
        return users.FirstOrDefault(u => u.AccountId == recent)
            ?? throw new InvalidOperationException($"Several Steam users found ({string.Join(", ", users.Select(u => u.AccountId))}); pick one with --user.");
    }

    public static bool IsRunning() => Process.GetProcessesByName("steam").Length > 0;

    /// <summary>Asks Steam to close itself ("steam -shutdown") and waits, like BoilR. Never kills it.</summary>
    public bool Shutdown(TimeSpan timeout)
    {
        if (!IsRunning()) return true;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(SteamExe, "-shutdown") { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not run '{SteamExe} -shutdown': {ex.Message}");
            return false;
        }
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (!IsRunning()) { Thread.Sleep(1000); return true; } // give it a moment to release files
            Thread.Sleep(500);
        }
        return !IsRunning();
    }

    public void Start()
    {
        if (IsRunning()) return;
        Process.Start(new ProcessStartInfo(SteamExe) { UseShellExecute = true })?.Dispose();
    }
}
