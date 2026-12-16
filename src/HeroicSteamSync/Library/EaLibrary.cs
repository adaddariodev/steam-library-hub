using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Win32;

namespace HeroicSteamSync.Library;

/// <summary>
/// Games installed with the EA app. Every EA game folder has __Installer\installerdata.xml with the game's
/// content ids and title; folders are found from the uninstall entries in the registry, the EA app's download
/// folder setting (user.downloadinplacedir in %LOCALAPPDATA%\Electronic Arts\EA Desktop\*.ini) and the usual
/// "EA Games" folders. Started with origin2://game/launch?offerIds=&lt;content ids&gt;, which the EA app handles.
/// The EA app keeps the list of games you own (but haven't installed) only on its servers, so only installed
/// games are found.
/// </summary>
public static class EaLibrary
{
    public static List<LibraryGame> Scan()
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

    /// <summary>The folder of the installed EA game with these content ids, or null.</summary>
    public static string? InstallDirOf(string contentIds) =>
        Scan().FirstOrDefault(g => g.Key == contentIds)?.InstallDir;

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

    /// <summary>The EA app's download folder from its settings file ("user.downloadinplacedir=D:\EA Games\").</summary>
    internal static IEnumerable<string> DownloadDirsFromIni(string ini)
    {
        foreach (var line in ini.Split('\n'))
        {
            var t = line.Trim();
            int eq = t.IndexOf('=');
            if (eq <= 0 || !t[..eq].Trim().StartsWith("user.downloadinplacedir", StringComparison.OrdinalIgnoreCase)) continue;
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
