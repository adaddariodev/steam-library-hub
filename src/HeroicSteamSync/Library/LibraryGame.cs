using System.Text.RegularExpressions;

namespace HeroicSteamSync.Library;

/// <summary>The launcher a game runs through: the three launchers of the sync menu, and the emulators on this PC.</summary>
public enum GameSource { Epic, Ubisoft, EA, Emulator }

/// <summary>
/// One game that can become a Steam shortcut, whatever launcher it comes from.
/// <para><see cref="FromEpic"/>: bought on Epic (in your Heroic library). Such games keep Heroic's link
/// (heroic://launch?appName=...) even when Ubisoft Connect or the EA app runs them, so Heroic recognises them.</para>
/// <para>Emulator games: <see cref="Key"/> is the game's file, <see cref="Platform"/> its system ("SNES", "PS2").</para>
/// </summary>
public sealed record LibraryGame(
    GameSource Source,
    string Key,
    string Title,
    bool IsInstalled,
    string? InstallDir,
    string LaunchUrl,
    bool FromEpic = false,
    bool IsApp = false,
    string? UnsupportedLauncher = null,
    string? ArtPortrait = null,
    string? ArtWide = null,
    string? ArtLogo = null,
    string? FormerKey = null,
    string? Platform = null)
{
    /// <summary>Identity of the game's shortcut: "epic:&lt;app name&gt;", "ubisoft:&lt;game id&gt;", "ea:&lt;offer id&gt;"
    /// (content ids for an installed EA game that isn't in your known EA library), "emulator:&lt;full path of the game's file&gt;".</summary>
    public string Id => FromEpic ? $"epic:{Key}" : $"{SourceKey(Source)}:{Key}";

    /// <summary>Separates several former keys in <see cref="FormerKey"/>.</summary>
    public const string FormerKeySeparator = "|";

    /// <summary>The <see cref="Id"/>s earlier versions gave this game's shortcut, so the sync updates it instead of adding a second one.</summary>
    public IEnumerable<string> FormerIds => FormerKey is null ? Array.Empty<string>()
        : FormerKey.Split(FormerKeySeparator, StringSplitOptions.RemoveEmptyEntries).Select(k => $"{SourceKey(Source)}:{k}");

    /// <summary>The first of <see cref="FormerIds"/>, or null.</summary>
    public string? FormerId => FormerIds.FirstOrDefault();

    /// <summary>Where the game was bought (an emulator game's system), for messages and name clashes.</summary>
    public string StoreLabel => FromEpic ? "Epic Games" : Platform ?? LauncherLabel(Source);

    public static string LauncherLabel(GameSource s) => s switch
    {
        GameSource.Epic => "Epic Games",
        GameSource.Ubisoft => "Ubisoft Connect",
        GameSource.Emulator => "Emulators",
        _ => "EA app",
    };

    public static string SourceKey(GameSource s) => s switch
    {
        GameSource.Epic => "epic",
        GameSource.Ubisoft => "ubisoft",
        GameSource.Emulator => "emulator",
        _ => "ea",
    };

    public static string EpicUrl(string appName) => $"heroic://launch?appName={appName}&runner=legendary";
    public static string UbisoftUrl(string gameId) => $"uplay://launch/{gameId}/0";
    public static string UbisoftInstallUrl(string gameId) => $"uplay://install/{gameId}";
    public static string EaUrl(string offerOrContentIds) => $"origin2://game/launch?offerIds={offerOrContentIds}&autoDownload=1";
}

/// <summary>Recognises the shortcuts this tool made, from their launch options.</summary>
public static partial class ManagedShortcut
{
    /// <summary>The <see cref="LibraryGame.Id"/> a shortcut belongs to, or null when the tool didn't make it.</summary>
    public static string? IdOf(string launchOptions)
    {
        var epic = Heroic.HeroicInstall.AppNameFromHeroicShortcut(launchOptions);
        if (epic is not null) return $"epic:{epic}";
        var m = OurUbisoft().Match(launchOptions);
        if (m.Success) return $"ubisoft:{m.Groups[1].Value}";
        m = OurEa().Match(launchOptions);
        if (m.Success) return $"ea:{m.Groups[1].Value}";
        m = OurEmulator().Match(launchOptions);
        if (m.Success) return $"emulator:{m.Groups[1].Value}";
        return null;
    }

    /// <summary>A Ubisoft Connect shortcut made by another tool (BoilR) or by hand: exe upc.exe + uplay://launch/&lt;id&gt;.</summary>
    public static bool IsOtherUbisoftShortcutFor(string exe, string launchOptions, string gameId) =>
        IdOf(launchOptions) is null && AnyUbisoft().Matches(exe + " " + launchOptions).Any(m => m.Groups[1].Value == gameId);

    [GeneratedRegex("(?:^|\\s)play \"uplay://launch/(\\d+)/")]
    private static partial Regex OurUbisoft();
    [GeneratedRegex("(?:^|\\s)play \"origin2://game/launch\\?offerIds=([^&\"]+)")]
    private static partial Regex OurEa();
    [GeneratedRegex("uplay://launch/(\\d+)")]
    private static partial Regex AnyUbisoft();
    [GeneratedRegex("(?:^|\\s)play \"emulator://[a-z0-9]+/([^\"]+)\"")]
    private static partial Regex OurEmulator();
}
