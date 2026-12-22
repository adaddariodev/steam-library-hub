using System.Runtime.Versioning;
using System.Text.Json;

namespace SteamLibraryHub.Heroic;

public sealed record EpicGame(
    string AppName,
    string Title,
    bool IsInstalled,
    bool IsDlc,
    string? ThirdPartyManagedApp,
    string? ArtSquare,
    string? ArtCover,
    string? ArtLogo);

/// <summary>
/// A game of your GOG library as Heroic keeps it (store_cache/gog_library.json, filled from GOG GamesDB).
/// Images: <see cref="ArtSquare"/> the vertical cover, <see cref="ArtCover"/> the wide one, <see cref="ArtBackground"/>
/// the background, <see cref="ArtIcon"/> the square icon, <see cref="ArtLogo"/> only when GamesDB was down.
/// </summary>
public sealed record GogGame(
    string AppName,
    string Title,
    bool IsDlc,
    string? ArtSquare,
    string? ArtCover,
    string? ArtLogo,
    string? ArtBackground,
    string? ArtIcon);

/// <summary>
/// The parts of Epic's catalog data the tool uses. Epic files apps such as Discord under the categories
/// "applications" + "software"; games always carry "games". Ubisoft-managed games name their Ubisoft game id.
/// </summary>
public sealed record EpicMetadata(IReadOnlyList<string> Categories, string? UbisoftGameId)
{
    /// <summary>Known categories without "games": an app (Discord, ...), not a game.</summary>
    public bool IsApp => Categories.Count > 0 && !Categories.Contains("games", StringComparer.OrdinalIgnoreCase);

    public static EpicMetadata? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("metadata", out var m) || m.ValueKind != JsonValueKind.Object) return null;
            var cats = new List<string>();
            if (m.TryGetProperty("categories", out var c) && c.ValueKind == JsonValueKind.Array)
                foreach (var x in c.EnumerateArray())
                    if (x.ValueKind == JsonValueKind.Object && x.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String)
                        cats.Add(p.GetString()!);
            string? gameId = null;
            if (m.TryGetProperty("customAttributes", out var ca) && ca.ValueKind == JsonValueKind.Object &&
                ca.TryGetProperty("GameID", out var gid) && gid.ValueKind == JsonValueKind.Object &&
                gid.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.All(char.IsDigit))
                gameId = v.GetString();
            return new EpicMetadata(cats, gameId);
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// Finds Heroic and reads its cached Epic library (store_cache/legendary_library.json) and GOG library
/// (store_cache/gog_library.json, installed games in gog_store/installed.json).
/// </summary>
public sealed class HeroicInstall
{
    public string ExePath { get; }
    public string DataDir { get; }

    public HeroicInstall(string exePath, string dataDir) { ExePath = exePath; DataDir = dataDir; }

    public string LibraryCachePath => Path.Combine(DataDir, "store_cache", "legendary_library.json");

    /// <summary>Heroic's cached GOG library: { "games": [ GameInfo, ... ] } (electron-store "gog_library").</summary>
    public string GogLibraryPath => Path.Combine(DataDir, "store_cache", "gog_library.json");

    /// <summary>Heroic's list of installed GOG games: { "installed": [ { appName, install_path, ... } ] }.</summary>
    public string GogInstalledPath => Path.Combine(DataDir, "gog_store", "installed.json");

    /// <summary>Heroic's private Legendary config folder (LEGENDARY_CONFIG_PATH it passes to legendary.exe).</summary>
    public string LegendaryConfigDir => Path.Combine(DataDir, "legendaryConfig", "legendary");

    /// <summary>Legendary's list of installed games: the up-to-date truth, unlike Heroic's library cache.</summary>
    public string InstalledJsonPath => Path.Combine(LegendaryConfigDir, "installed.json");

    /// <summary>The legendary.exe Heroic ships (resources\app.asar.unpacked\build\bin\x64\win32).</summary>
    public string LegendaryExe => Path.Combine(Path.GetDirectoryName(ExePath)!, "resources", "app.asar.unpacked",
        "build", "bin", "x64", "win32", "legendary.exe");

    /// <summary>Legendary's cached Epic catalog data for a game: metadata\&lt;app name&gt;.json.</summary>
    public string MetadataPath(string appName) => Path.Combine(LegendaryConfigDir, "metadata", appName + ".json");

    public EpicMetadata? ReadMetadata(string appName)
    {
        var path = MetadataPath(appName);
        if (!File.Exists(path)) return null;
        try { return EpicMetadata.Parse(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public sealed record InstalledGame(string AppName, string InstallPath, string Executable, JsonElement? PrereqInfo);

    /// <summary>Games installed through Heroic/Legendary, keyed by app name. Empty when nothing is installed yet.</summary>
    public Dictionary<string, InstalledGame> ReadInstalled()
    {
        var result = new Dictionary<string, InstalledGame>(StringComparer.Ordinal);
        if (!File.Exists(InstalledJsonPath)) return result;
        using var doc = JsonDocument.Parse(File.ReadAllText(InstalledJsonPath));
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            var g = p.Value;
            if (g.ValueKind != JsonValueKind.Object) continue;
            JsonElement? prereq = g.TryGetProperty("prereq_info", out var pi) && pi.ValueKind == JsonValueKind.Object ? pi.Clone() : null;
            result[p.Name] = new InstalledGame(p.Name, Str(g, "install_path") ?? "", Str(g, "executable") ?? "", prereq);
        }
        return result;
    }

    /// <summary>Heroic's "default install path" setting, or Heroic's own default (%USERPROFILE%\Games\Heroic).</summary>
    public string DefaultInstallPath()
    {
        var config = Path.Combine(DataDir, "config.json");
        if (File.Exists(config))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(config));
                var found = FindString(doc.RootElement, "defaultInstallPath");
                if (!string.IsNullOrWhiteSpace(found)) return found;
            }
            catch (JsonException) { }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games", "Heroic");
    }

    private static string? FindString(JsonElement e, string name)
    {
        if (e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject())
            {
                if (p.Name == name && p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString();
                if (FindString(p.Value, name) is { } inner) return inner;
            }
        return null;
    }

    public static HeroicInstall Locate(string? exeOverride, string? dataOverride)
    {
        string dataDir = dataOverride ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "heroic");

        string? exe = exeOverride;
        if (exe is null && OperatingSystem.IsWindows()) exe = FindExeFromRegistry();
        if (exe is null)
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "heroic", "Heroic.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Heroic", "Heroic.exe"),
            };
            exe = candidates.FirstOrDefault(File.Exists);
        }
        if (exe is null)
            throw new FileNotFoundException("Heroic.exe not found. Install Heroic, or pass --heroic-exe \"C:\\path\\to\\Heroic.exe\".");
        return new HeroicInstall(exe, dataDir);
    }

    [SupportedOSPlatform("windows")]
    private static string? FindExeFromRegistry()
    {
        var hives = new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine };
        foreach (var hive in hives)
        {
            using var uninstall = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null) continue;
            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var app = uninstall.OpenSubKey(name);
                if (app?.GetValue("DisplayName") is not string display || !display.StartsWith("Heroic", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (app.GetValue("InstallLocation") is string dir)
                {
                    var exe = Path.Combine(dir, "Heroic.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
        }
        return null;
    }

    public List<EpicGame> ReadLibrary()
    {
        if (!File.Exists(LibraryCachePath))
            throw new FileNotFoundException(
                $"Heroic's Epic library cache was not found at {LibraryCachePath}. Open Heroic, sign in to Epic and let the library load once.");
        return ParseLibrary(File.ReadAllText(LibraryCachePath));
    }

    /// <summary>Parses Heroic's electron-store file: { "library": [ GameInfo, ... ], ... }.</summary>
    public static List<EpicGame> ParseLibrary(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("library", out var lib) || lib.ValueKind != JsonValueKind.Array)
            return new List<EpicGame>();

        var games = new List<EpicGame>();
        foreach (var g in lib.EnumerateArray())
        {
            string? appName = Str(g, "app_name");
            string? title = Str(g, "title");
            if (string.IsNullOrWhiteSpace(appName) || string.IsNullOrWhiteSpace(title)) continue;
            bool isDlc = g.TryGetProperty("install", out var install) && install.ValueKind == JsonValueKind.Object
                         && install.TryGetProperty("is_dlc", out var dlc) && dlc.ValueKind == JsonValueKind.True;
            bool installed = g.TryGetProperty("is_installed", out var inst) && inst.ValueKind == JsonValueKind.True;
            games.Add(new EpicGame(appName, title.Trim(), installed, isDlc,
                Str(g, "thirdPartyManagedApp"), Url(g, "art_square"), Url(g, "art_cover"), Url(g, "art_logo")));
        }
        return games;
    }

    // ---- GOG (Heroic's own GOG integration, with gogdl inside) ----

    /// <summary>Heroic's own entry for the "Galaxy Common Redistributables" (VC++ and other runtimes), not a game.</summary>
    public const string GogRedistAppName = "gog-redist";

    public List<GogGame> ReadGogLibrary()
    {
        if (!File.Exists(GogLibraryPath))
            throw new FileNotFoundException(
                $"Heroic's GOG library cache was not found at {GogLibraryPath}. Open Heroic, sign in to GOG and let the library load once.");
        return ParseGogLibrary(File.ReadAllText(GogLibraryPath));
    }

    /// <summary>Parses Heroic's GOG library cache: { "games": [ GameInfo, ... ] }.</summary>
    public static List<GogGame> ParseGogLibrary(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("games", out var lib) || lib.ValueKind != JsonValueKind.Array)
            return new List<GogGame>();

        var games = new List<GogGame>();
        foreach (var g in lib.EnumerateArray())
        {
            if (g.ValueKind != JsonValueKind.Object) continue;
            string? appName = Str(g, "app_name");
            string? title = Str(g, "title");
            if (string.IsNullOrWhiteSpace(appName) || string.IsNullOrWhiteSpace(title)) continue;
            bool isDlc = appName == GogRedistAppName ||
                         (g.TryGetProperty("install", out var install) && install.ValueKind == JsonValueKind.Object
                          && install.TryGetProperty("is_dlc", out var dlc) && dlc.ValueKind == JsonValueKind.True);
            games.Add(new GogGame(appName, title.Trim(), isDlc, Url(g, "art_square"), Url(g, "art_cover"), Url(g, "art_logo"),
                Url(g, "art_background"), Url(g, "art_icon")));
        }
        return games;
    }

    /// <summary>Installed GOG games: GOG id → game folder. Empty when nothing is installed yet.</summary>
    public Dictionary<string, string> ReadGogInstalled() =>
        File.Exists(GogInstalledPath) ? ParseGogInstalled(File.ReadAllText(GogInstalledPath)) : new(StringComparer.Ordinal);

    /// <summary>Parses gog_store/installed.json: { "installed": [ { "appName", "install_path", "is_dlc", ... } ] }.</summary>
    public static Dictionary<string, string> ParseGogInstalled(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("installed", out var list) || list.ValueKind != JsonValueKind.Array)
            return result;
        foreach (var g in list.EnumerateArray())
        {
            if (g.ValueKind != JsonValueKind.Object || Str(g, "appName") is not { Length: > 0 } appName) continue;
            if (g.TryGetProperty("is_dlc", out var dlc) && dlc.ValueKind == JsonValueKind.True) continue;
            result[appName] = Str(g, "install_path") ?? "";
        }
        return result;
    }

    /// <summary>The GOG id of any Heroic GOG shortcut (heroic://launch?appName=&lt;id&gt;&amp;runner=gog), or null.</summary>
    public static string? GogIdFromHeroicShortcut(string launchOptions)
    {
        var m = System.Text.RegularExpressions.Regex.Match(launchOptions, "heroic://launch\\?appName=([^&\"]+)&runner=gog(?![\\w-])");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Url(JsonElement e, string name)
    {
        var s = Str(e, name);
        return s is not null && (s.StartsWith("http://") || s.StartsWith("https://")) ? s : null;
    }

    // ---- Shortcut format: identical to Heroic's own "Add to Steam" (nonesteamgame.ts, buildShortcutEntryConfig) ----

    public string ShortcutExe => $"\"{ExePath}\"";
    public string ShortcutStartDir => $"\"{Path.GetDirectoryName(ExePath)}\"";
    public static string LaunchOptionsFor(string appName) => $"--no-gui \"heroic://launch?appName={appName}&runner=legendary\"";

    /// <summary>Same test Heroic uses to recognise its own shortcut for a game, so neither tool adds a duplicate.</summary>
    public static bool IsHeroicShortcutFor(string launchOptions, string appName) =>
        launchOptions.Contains("heroic://launch", StringComparison.Ordinal) &&
        (launchOptions.Contains($"appName={appName}&runner=legendary", StringComparison.Ordinal) ||
         launchOptions.Contains($"launch/{appName}\"", StringComparison.Ordinal) ||
         launchOptions.Contains($"launch/legendary/{appName}\"", StringComparison.Ordinal));

    /// <summary>The Epic app name of any Heroic Epic shortcut, or null.</summary>
    public static string? AppNameFromHeroicShortcut(string launchOptions)
    {
        var m = System.Text.RegularExpressions.Regex.Match(launchOptions, "heroic://launch\\?appName=([^&\"]+)&runner=legendary");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Shortcuts made by BoilR or by hand for the official Epic launcher (com.epicgames.launcher://...%3A&lt;appName&gt;?action=launch).</summary>
    public static bool IsEpicLauncherShortcutFor(string exe, string launchOptions, string appName) =>
        (exe + " " + launchOptions).Contains($"%3A{appName}?action=launch", StringComparison.OrdinalIgnoreCase);
}
