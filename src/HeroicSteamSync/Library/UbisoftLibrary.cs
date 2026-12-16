using System.Runtime.Versioning;
using Microsoft.Win32;

namespace HeroicSteamSync.Library;

/// <summary>
/// Games installed with Ubisoft Connect, read the way BoilR does (platforms/uplay): every
/// HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\&lt;id&gt; with an existing InstallDir, named by the
/// "Uplay Install &lt;id&gt;" uninstall entry. Started with uplay://launch/&lt;id&gt;/0.
/// Ubisoft Connect keeps the list of games you own (but haven't installed) only on its servers, so only
/// installed games are found.
/// </summary>
public static class UbisoftLibrary
{
    private const string InstallsKey = @"SOFTWARE\Ubisoft\Launcher\Installs";

    public static List<LibraryGame> Scan()
    {
        var games = new List<LibraryGame>();
        if (!OperatingSystem.IsWindows()) return games;
        try
        {
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var installs = hklm.OpenSubKey(InstallsKey);
                if (installs is null) continue;
                foreach (var id in installs.GetSubKeyNames())
                {
                    if (!id.All(char.IsDigit) || games.Any(g => g.Key == id)) continue;
                    var dir = InstallDirOf(id);
                    if (dir is null) continue;
                    var title = DisplayName(hklm, id) ?? Path.GetFileName(dir.TrimEnd('\\', '/'));
                    games.Add(new LibraryGame(GameSource.Ubisoft, id, title.Trim(), true, dir, LibraryGame.UbisoftUrl(id)));
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Console.Error.WriteLine($"Could not read Ubisoft Connect's games from the registry: {ex.Message}");
        }
        return games;
    }

    /// <summary>The game's folder when Ubisoft Connect lists it as installed and the folder exists; otherwise null.</summary>
    public static string? InstallDirOf(string gameId)
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = hklm.OpenSubKey($@"{InstallsKey}\{gameId}");
            if (key?.GetValue("InstallDir") is string raw && !string.IsNullOrWhiteSpace(raw))
            {
                var dir = NormalizeDir(raw);
                if (dir is not null && Directory.Exists(dir)) return dir;
            }
        }
        return null;
    }

    /// <summary>Ubisoft writes paths like "D:/Ubisoft/games/Game/"; make them "D:\Ubisoft\games\Game".</summary>
    internal static string? NormalizeDir(string raw)
    {
        try { return Path.GetFullPath(raw.Trim().Replace('/', Path.DirectorySeparatorChar)).TrimEnd('\\', '/'); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    [SupportedOSPlatform("windows")]
    private static string? DisplayName(RegistryKey hklm, string id)
    {
        using var key = hklm.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install {id}");
        return key?.GetValue("DisplayName") as string is { Length: > 0 } name ? name : null;
    }
}
