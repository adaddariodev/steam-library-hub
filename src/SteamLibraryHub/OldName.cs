using SteamLibraryHub.Library;
using SteamLibraryHub.Steam;
using SteamLibraryHub.Vdf;

namespace SteamLibraryHub;

/// <summary>
/// Up to 0.10.0 the program was called HeroicSteamSync (HeroicSteamSync.exe, %LOCALAPPDATA%\HeroicSteamSync). This
/// brings what those versions left over to the new name: the settings and records, and the shortcuts in Steam.
/// </summary>
public static class OldName
{
    public const string Program = "HeroicSteamSync";

    public static string DefaultStateDir() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program);

    /// <summary>
    /// Copies the old version's files (settings, records, caches, backups; not the program) to the new folder, once:
    /// nothing is copied when the new folder has settings already, and no file there is overwritten. The old files
    /// stay, because the shortcuts run the old program until the next sync. Returns true when it copied something.
    /// </summary>
    public static bool CopyState(string oldDir, string newDir)
    {
        const string Settings = "settings.json", Log = "last-sync.log";
        if (!Directory.Exists(oldDir) || File.Exists(Path.Combine(newDir, Settings))) return false;
        static bool Is(string file, string name) => Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase);
        bool copied = false;
        // The settings go last: when a copy is interrupted, the next run does the rest.
        foreach (var from in Restore.ToolFiles(oldDir).Where(f => !Is(f, Log)).OrderBy(f => Is(f, Settings)))
        {
            var to = Path.Combine(newDir, Path.GetRelativePath(oldDir, from));
            if (File.Exists(to)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            var tmp = to + ".tmp";
            File.Copy(from, tmp, overwrite: true);
            File.Move(tmp, to);
            copied = true;
        }
        return copied;
    }

    /// <summary>The shortcut starts the program under its old file name (HeroicSteamSync*.exe).</summary>
    internal static bool Runs(KvNode entry) =>
        Restore.IsProgramExe(entry.GetString("Exe"), Program) && ManagedShortcut.IdOf(entry.GetString("LaunchOptions")) is not null;

    /// <summary>The running program still has the old file name (you kept it), so there is nothing to change.</summary>
    internal static bool IsTarget(ShortcutTarget target) => Restore.IsProgramExe(target.Exe, Program);

    /// <summary>
    /// Points a shortcut of the old program at this one. For the games a sync otherwise leaves alone (a launcher you
    /// didn't pick, a game no longer in your library): they would stop starting once the old program is deleted.
    /// </summary>
    internal static void Retarget(KvNode entry, ShortcutTarget self) =>
        ShortcutsFile.Retarget(entry, self.Exe, self.StartDir, self.LaunchOptionsForUrl(LinkOf(entry.GetString("LaunchOptions"))));

    /// <summary>The link in "play "heroic://..."".</summary>
    private static string LinkOf(string launchOptions)
    {
        var s = launchOptions.Trim();
        if (s.StartsWith("play ", StringComparison.Ordinal)) s = s[5..].Trim();
        return s.Trim('"');
    }
}
