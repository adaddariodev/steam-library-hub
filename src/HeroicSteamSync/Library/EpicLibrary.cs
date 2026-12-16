using HeroicSteamSync.Heroic;

namespace HeroicSteamSync.Library;

/// <summary>Turns the Heroic (Epic) library into <see cref="LibraryGame"/>s.</summary>
public static class EpicLibrary
{
    /// <param name="library">Heroic's library cache.</param>
    /// <param name="installed">Legendary's installed.json (app name → install folder); null when it doesn't exist yet,
    /// then Heroic's cached "installed" flag is used.</param>
    /// <param name="metadata">Legendary's catalog data per app name (categories, Ubisoft game id).</param>
    /// <param name="ubisoftInstallDir">Where Ubisoft Connect installed a Ubisoft game id, or null.</param>
    public static List<LibraryGame> FromHeroic(IEnumerable<EpicGame> library, IReadOnlyDictionary<string, string>? installed,
        Func<string, EpicMetadata?> metadata, Func<string, string?> ubisoftInstallDir)
    {
        var result = new List<LibraryGame>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in library)
        {
            if (g.IsDlc || !seen.Add(g.AppName)) continue; // DLC are installed with their game, not launched on their own
            var meta = metadata(g.AppName);
            string? dir = installed is not null && installed.TryGetValue(g.AppName, out var d) && d.Length > 0 ? d : null;
            bool isInstalled = installed?.ContainsKey(g.AppName) ?? g.IsInstalled;
            var source = GameSource.Epic;
            string? unsupported = null;

            if (g.ThirdPartyManagedApp is { } tp)
            {
                // Heroic's own rule (legendary/library.ts): "ubisoftconnect" → Ubisoft, "origin" / "the ea app" → EA.
                var t = tp.Trim().ToLowerInvariant();
                if (t is "ubisoftconnect" or "ubisoft connect" or "uplay" or "ubisoft")
                {
                    source = GameSource.Ubisoft;
                    dir = meta?.UbisoftGameId is { } id ? ubisoftInstallDir(id) : null;
                    isInstalled = dir is not null || g.IsInstalled;
                }
                else if (t is "origin" or "the ea app" or "ea app" or "ea")
                {
                    source = GameSource.EA;
                    dir = null;
                    isInstalled = g.IsInstalled;
                }
                else unsupported = tp;
            }

            result.Add(new LibraryGame(source, g.AppName, g.Title, isInstalled, dir, LibraryGame.EpicUrl(g.AppName),
                FromEpic: true, IsApp: meta?.IsApp == true, UnsupportedLauncher: unsupported,
                ArtPortrait: g.ArtSquare, ArtWide: g.ArtCover, ArtLogo: g.ArtLogo));
        }
        return result;
    }

    /// <summary>The Ubisoft game ids of Epic games that Ubisoft Connect runs (so a Ubisoft Connect scan doesn't list them twice).</summary>
    public static HashSet<string> UbisoftIdsOf(IEnumerable<EpicGame> library, Func<string, EpicMetadata?> metadata) =>
        library.Where(g => g.ThirdPartyManagedApp is not null)
            .Select(g => metadata(g.AppName)?.UbisoftGameId).OfType<string>().ToHashSet(StringComparer.Ordinal);
}
