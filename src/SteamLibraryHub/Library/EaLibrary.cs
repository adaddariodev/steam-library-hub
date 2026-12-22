using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SteamLibraryHub.Library;

/// <summary>
/// Your EA app games: the ones you own (<see cref="EaOwned"/>) and the installed ones. Every EA game folder has __Installer\installerdata.xml with the game's
/// content ids and title; folders are found from the uninstall entries in the registry, the EA app's download
/// folder setting (downloadinplacedir in %LOCALAPPDATA%\Electronic Arts\EA Desktop\*.ini and
/// %PROGRAMDATA%\EA Desktop\machine.ini) and the usual "EA Games" folders. Started with
/// origin2://game/launch?offerIds=&lt;content ids&gt; (the EA app reads the ids of that link as content ids).
/// </summary>
public static class EaLibrary
{
    /// <summary>Every game you own, installed or not. <paramref name="ownedKnown"/> is false when only the installed ones could be found.</summary>
    public static List<LibraryGame> Scan(EaOwned library, Func<string, CancellationToken, Task<string?>> httpGet, out bool ownedKnown)
    {
        var owned = library.Read(httpGet);
        ownedKnown = owned is not null;
        return Merge(owned ?? new(), ScanInstalled());
    }

    internal static List<LibraryGame> Merge(List<List<EaOffer>> owned, List<LibraryGame> installed)
    {
        var left = installed.ToList();
        var games = new List<LibraryGame>();
        foreach (var offers in owned)
        {
            var first = offers[0];
            var ids = offers.Select(o => o.ContentId).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            var onDisk = left.FirstOrDefault(g => g.Key.Split(',').Any(ids.Contains));
            if (onDisk is not null) left.Remove(onDisk);
            // The EA app reads the ids of an origin2:// launch link as content ids: an offer id there is "not found" and
            // the EA app shows its "Removed games" list instead of starting the game (seen with 0.7-0.8, Dec 2026).
            // So the link (and the shortcut's identity) uses the game's content ids; the offer id is kept only to find
            // shortcuts 0.7-0.8 made.
            string key = ids.Count > 0 ? string.Join(",", ids) : first.OfferId;
            var former = new[] { first.OfferId, onDisk?.Key }.OfType<string>().Where(k => k != key).Distinct(StringComparer.Ordinal);
            games.Add(new LibraryGame(GameSource.EA, key, first.Title, onDisk is not null, onDisk?.InstallDir,
                LibraryGame.EaUrl(key), ArtPortrait: first.CoverUrl, ArtWide: first.WideUrl,
                FormerKey: string.Join(LibraryGame.FormerKeySeparator, former) is { Length: > 0 } f ? f : null));
        }
        games.AddRange(left);
        return games;
    }

    /// <summary>Installed games; their key is the content ids joined with commas.</summary>
    public static List<LibraryGame> ScanInstalled()
    {
        var games = new List<LibraryGame>();
        if (!OperatingSystem.IsWindows()) return games;
        foreach (var dir in CandidateDirs())
        {
            var manifest = Path.Combine(dir, "__Installer", "installerdata.xml");
            if (!File.Exists(manifest)) continue;
            string xml;
            try { xml = File.ReadAllText(manifest); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            if (ParseInstallerData(xml, Path.GetFileName(dir)) is not { } info) continue;
            var key = string.Join(",", info.ContentIds);
            if (games.Any(g => g.Key == key)) continue;
            games.Add(new LibraryGame(GameSource.EA, key, info.Title, true, dir, LibraryGame.EaUrl(key)));
        }
        return games;
    }

    /// <summary>
    /// The content ids to put in an origin2:// link for <paramref name="ids"/> (an offer id from a 0.7-0.8 shortcut),
    /// from the library the last sync remembered; null when it isn't known.
    /// </summary>
    public static string? ContentIdsForLink(string ids, EaOwned library)
    {
        if (ids.Contains(',')) return null; // already content ids
        var content = library.ContentIdsFor(ids);
        return content.Count > 0 ? string.Join(",", content) : null;
    }

    /// <summary>The folder of the installed EA game a shortcut belongs to (offer id or content ids), or null.</summary>
    public static string? InstallDirOf(string key, EaOwned library)
    {
        var ids = library.ContentIdsOf(key);
        ids.UnionWith(key.Split(','));
        return ScanInstalled().FirstOrDefault(g => g.Key == key || g.Key.Split(',').Any(ids.Contains))?.InstallDir;
    }

    /// <summary>Title and content ids from an installerdata.xml (DiP manifest, old and new layouts).</summary>
    internal static (string Title, List<string> ContentIds)? ParseInstallerData(string xml, string folderName)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException) { return null; }

        var ids = doc.Descendants().Where(e => e.Name.LocalName.Equals("contentID", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Value.Trim()).Where(v => v.Length > 0 && !v.Contains('&') && !v.Contains('"'))
            .Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return null;

        string? title = null;
        // New layout: <gameTitles><gameTitle locale="en_US">Title</gameTitle></gameTitles>
        var titles = doc.Descendants().Where(e => e.Name.LocalName == "gameTitle").ToList();
        title = titles.FirstOrDefault(t => Locale(t) == "en_us")?.Value ?? titles.FirstOrDefault()?.Value;
        // Old layout: <localeInfo locale="en_US"><title>Title</title></localeInfo>
        if (string.IsNullOrWhiteSpace(title))
        {
            var infos = doc.Descendants().Where(e => e.Name.LocalName == "localeInfo").ToList();
            var info = infos.FirstOrDefault(i => Locale(i) == "en_us") ?? infos.FirstOrDefault();
            title = info?.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value;
        }
        if (string.IsNullOrWhiteSpace(title)) title = folderName;
        return (title.Trim(), ids);

        static string? Locale(XElement e) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "locale")?.Value.ToLowerInvariant();
    }

    /// <summary>The EA app's download folder from its settings files ("user.downloadinplacedir=D:\EA Games\", or "machine." in machine.ini).</summary>
    internal static IEnumerable<string> DownloadDirsFromIni(string ini)
    {
        foreach (var line in ini.Split('\n'))
        {
            var t = line.Trim();
            int eq = t.IndexOf('=');
            if (eq <= 0 || !t[..eq].Contains(".downloadinplacedir", StringComparison.OrdinalIgnoreCase)) continue;
            var v = t[(eq + 1)..].Trim().Trim('"');
            if (v.Length > 0) yield return v;
        }
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> CandidateDirs()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dirs = new List<string>();
        void AddGameDir(string? d)
        {
            if (string.IsNullOrWhiteSpace(d)) return;
            try { d = Path.GetFullPath(d.Trim().Trim('"')).TrimEnd('\\', '/'); } catch { return; }
            if (seen.Add(d)) dirs.Add(d);
        }
        void AddLibrary(string? lib)
        {
            if (string.IsNullOrWhiteSpace(lib)) return;
            try { if (Directory.Exists(lib)) foreach (var d in Directory.GetDirectories(lib)) AddGameDir(d); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        // 1. Uninstall entries (every EA game makes one; InstallLocation is its folder)
        try
        {
            foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var name in uninstall.GetSubKeyNames())
                {
                    using var app = uninstall.OpenSubKey(name);
                    if (app?.GetValue("InstallLocation") is string loc && loc.Length > 0 &&
                        File.Exists(Path.Combine(loc, "__Installer", "installerdata.xml")))
                        AddGameDir(loc);
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }

        // 2. The EA app's download folder setting
        var eaSettings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Electronic Arts", "EA Desktop");
        try
        {
            if (Directory.Exists(eaSettings))
                foreach (var ini in Directory.GetFiles(eaSettings, "*.ini"))
                    foreach (var lib in DownloadDirsFromIni(File.ReadAllText(ini))) AddLibrary(lib);
            var machine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "EA Desktop", "machine.ini");
            if (File.Exists(machine))
                foreach (var lib in DownloadDirsFromIni(File.ReadAllText(machine))) AddLibrary(lib);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        // 3. The usual folders
        AddLibrary(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EA Games"));
        AddLibrary(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Origin Games"));
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            AddLibrary(Path.Combine(drive.RootDirectory.FullName, "EA Games"));
            AddLibrary(Path.Combine(drive.RootDirectory.FullName, "Origin Games"));
        }
        return dirs;
    }
}
