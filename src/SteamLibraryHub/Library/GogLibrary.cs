using SteamLibraryHub.Heroic;

namespace SteamLibraryHub.Library;

/// <summary>
/// Turns Heroic's GOG library into <see cref="LibraryGame"/>s. Heroic signs in to GOG itself (with gogdl inside),
/// so GOG Galaxy isn't needed. A game is installed when Heroic lists it in gog_store/installed.json.
/// </summary>
public static class GogLibrary
{
    /// <param name="library">Heroic's GOG library cache.</param>
    /// <param name="installed">Heroic's installed GOG games: GOG id → game folder.</param>
    public static List<LibraryGame> FromHeroic(IEnumerable<GogGame> library, IReadOnlyDictionary<string, string> installed)
    {
        var result = new List<LibraryGame>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in library)
        {
            if (g.IsDlc || !seen.Add(g.AppName)) continue; // DLC are installed with their game; "gog-redist" is runtimes
            bool isInstalled = installed.TryGetValue(g.AppName, out var dir);
            result.Add(new LibraryGame(GameSource.Gog, g.AppName, g.Title, isInstalled, string.IsNullOrWhiteSpace(dir) ? null : dir,
                LibraryGame.GogUrl(g.AppName), ArtPortrait: g.ArtSquare, ArtWide: g.ArtCover, ArtLogo: g.ArtLogo,
                ArtHero: AsJpeg(g.ArtBackground), ArtIcon: g.ArtIcon));
        }
        return result;
    }

    /// <summary>
    /// GOG's image server gives every image as .jpg, .png or .webp (the extension picks the format). Heroic asks for
    /// the background as .webp; Steam's library takes JPEG and PNG, so the tool asks for .jpg.
    /// </summary>
    internal static string? AsJpeg(string? url)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Query.Length > 0 ||
            !uri.Host.EndsWith("gog-statics.com", StringComparison.OrdinalIgnoreCase) ||
            !url.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return url;
        return url[..^".webp".Length] + ".jpg";
    }
}
