using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SteamLibraryHub.Heroic;
using SteamLibraryHub.Library;
using SteamLibraryHub.Steam;
using SteamLibraryHub.Vdf;

namespace SteamLibraryHub;

public sealed class RestoreOptions
{
    /// <summary>Show what would be removed; change nothing.</summary>
    public bool DryRun { get; init; }
    /// <summary>Don't ask before removing (for scripts). Without it, a restore that can't ask changes nothing.</summary>
    public bool Yes { get; init; }
    /// <summary>On by default: if Steam is open, close it cleanly, restore, and start it again.</summary>
    public bool RestartSteam { get; init; } = true;
    /// <summary>On by default: one zip with every file the restore changes or deletes, as it was before.</summary>
    public bool Backup { get; init; } = true;
    /// <summary>Where the backup zip goes. Not in <see cref="StateDir"/>, which the restore empties.</summary>
    public string BackupDir { get; init; } = DefaultBackupDir();
    /// <summary>The tool's own folder (settings, records, caches, the log, the sync backups).</summary>
    public string StateDir { get; init; } = SyncOptions.DefaultStateDir();
    /// <summary>The folder of the versions up to 0.10.0, when the program had another name; null = don't look for one.</summary>
    public string? OldStateDir { get; init; }
    /// <summary>The running program, so its shortcuts are recognised even when it was renamed.</summary>
    public string? SelfExe { get; init; } = DefaultSelfExe();
    /// <summary>
    /// Only these launchers' games: they leave Steam, and the launchers are turned off in the settings so later syncs
    /// don't add them again. The rest of the tool stays. Null = the whole restore.
    /// </summary>
    public IReadOnlySet<GameSource>? Sources { get; init; }
    /// <summary>The launcher that runs an "epic:..." game: Ubisoft Connect or the EA app for some games bought on Epic, as
    /// in the sync. Used with <see cref="Sources"/>; an id it doesn't know is an Epic game.</summary>
    public IReadOnlyDictionary<string, GameSource> EpicRunBy { get; init; } = new Dictionary<string, GameSource>();
    /// <summary>Tests replace the check for an open Steam with this.</summary>
    internal Func<bool> SteamRunning { get; init; } = SteamInstall.IsRunning;

    public static string DefaultBackupDir()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return docs.Length > 0 ? docs : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private static string? DefaultSelfExe()
    {
        var p = Environment.ProcessPath;
        return p is null || Path.GetFileNameWithoutExtension(p).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? null : p;
    }
}

/// <summary>
/// The "restore": takes out of Steam and off this PC everything the tool ever added, from any launcher (Epic, GOG,
/// Ubisoft Connect, EA app and any source added later), and leaves the rest of Steam as it is:
/// <list type="bullet">
/// <item>the tool's shortcuts (every shortcut that runs this program, plus the Heroic-format ones the tool kept
/// images for); shortcuts you or other tools made stay, byte for byte;</item>
/// <item>the tool's collections (any collection whose key starts with "heroicsync-") and the library shelves that
/// show them; the tool's games are taken out of your own collections (Installed, Favorites, Hidden, ...);</item>
/// <item>the library images and icons of the removed shortcuts, and the tool's "Steam Store" notes (your own notes
/// stay);</item>
/// <item>the tool's folder, %LOCALAPPDATA%\SteamLibraryHub: settings, records, caches, the log and the sync
/// backups. The program itself is kept.</item>
/// </list>
/// Launchers, installed games, ROMs and emulators are never touched. Before changing anything, every file that
/// changes or is deleted is copied into one zip.
/// <para>With <see cref="RestoreOptions.Sources"/> it removes one or more launchers' games the same way, and keeps
/// everything else, the tool's own files included.</para>
/// </summary>
public static partial class Restore
{
    /// <summary>What the restore does in one Steam account.</summary>
    internal sealed class UserPlan
    {
        public required SteamUser User { get; init; }
        /// <summary>Removed shortcuts: name, and the launcher (empty when unknown).</summary>
        public List<(string Name, string Launcher)> Games { get; } = new();
        public int KeptShortcuts { get; set; }
        /// <summary>With <see cref="RestoreOptions.Sources"/>: the ids of the removed shortcuts.</summary>
        public HashSet<uint> RemovedIds { get; } = new();
        /// <summary>Epic removed: the games bought on Epic that stay because another launcher runs them.</summary>
        public int KeptBoughtOnEpic { get; set; }
        /// <summary>The new shortcuts.vdf; null = unchanged.</summary>
        public byte[]? Shortcuts { get; set; }
        /// <summary>The new collections file; null = unchanged.</summary>
        public string? Collections { get; set; }
        public List<string> DeletedCollections { get; } = new();
        public List<string> CleanedCollections { get; } = new();
        /// <summary>Grid files to delete.</summary>
        public List<string> Images { get; } = new();
        /// <summary>Notes files: new content, or null to delete the file.</summary>
        public List<(string Path, string? Json)> Notes { get; } = new();
        /// <summary>Temporary files a sync left after an interruption.</summary>
        public List<string> TempFiles { get; } = new();
        public List<string> Warnings { get; } = new();

        public bool ChangesSteamFiles => Shortcuts is not null || Collections is not null || Notes.Count > 0;
        public bool IsEmpty => !ChangesSteamFiles && Images.Count == 0 && TempFiles.Count == 0;

        /// <summary>Every existing file this plan changes or deletes, for the backup.</summary>
        public IEnumerable<string> Touched()
        {
            if (Shortcuts is not null && File.Exists(User.ShortcutsPath)) yield return User.ShortcutsPath;
            if (Collections is not null && File.Exists(User.CollectionsPath)) yield return User.CollectionsPath;
            foreach (var (path, _) in Notes) yield return path;
            foreach (var path in Images) yield return path;
        }
    }

    // ------------------------------------------------------------------ what belongs to the tool

    /// <summary>
    /// True for a shortcut the tool made or took over: one that runs this program (any launcher, any version), or one
    /// in Heroic's own "Add to Steam" format (what --direct-heroic writes) that the tool kept images for. Heroic's
    /// own shortcuts the tool never synced, and every shortcut you or other tools made, are not.
    /// </summary>
    internal static bool IsOurs(KvNode entry, IReadOnlySet<uint> recorded, string? selfExe)
    {
        string exe = entry.GetString("Exe"), launchOptions = entry.GetString("LaunchOptions");
        if (RunsTool(exe, launchOptions, selfExe)) return true;
        if (ManagedShortcut.IdOf(launchOptions) is null) return false;
        if (launchOptions.Contains("heroic://", StringComparison.Ordinal)) return recorded.Contains(ShortcutsFile.ShortIdOf(entry));
        return true;
    }

    /// <summary>The shortcut starts this program: SteamLibraryHub*.exe (HeroicSteamSync*.exe up to 0.10.0), the running exe,
    /// or dotnet with its dll.</summary>
    internal static bool RunsTool(string exe, string launchOptions, string? selfExe)
    {
        var path = exe.Trim().Trim('"');
        var name = path[(path.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        if (ProgramNames.Any(p => IsProgramExe(exe, p))) return true;
        if (selfExe is not null && path.Length > 0 && path.Equals(selfExe.Trim('"'), StringComparison.OrdinalIgnoreCase)) return true;
        return (name.Equals("dotnet", StringComparison.OrdinalIgnoreCase) || name.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)) &&
               ProgramNames.Any(p => launchOptions.Contains(p + ".dll", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The program's file name, now and up to 0.10.0.</summary>
    private static readonly string[] ProgramNames = { "SteamLibraryHub", OldName.Program };

    /// <summary>A shortcut's Exe is this program: "Name.exe", or a release's "Name-1.2.3-win-x64.exe".</summary>
    internal static bool IsProgramExe(string exe, string program)
    {
        var path = exe.Trim().Trim('"');
        var name = path[(path.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        return name.StartsWith(program, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The launcher of a tool shortcut, from its id ("ubisoft:..." → Ubisoft Connect), for messages.</summary>
    internal static string LauncherOf(KvNode entry)
    {
        var id = ManagedShortcut.IdOf(entry.GetString("LaunchOptions"));
        int colon = id?.IndexOf(':') ?? -1;
        if (colon <= 0) return "";
        var key = id![..colon];
        foreach (var s in Enum.GetValues<GameSource>())
            if (LibraryGame.SourceKey(s) == key) return LibraryGame.LauncherLabel(s);
        return key;
    }

    /// <summary>Grid files of one shortcut id: its image slots (any type), Steam's logo position file, and leftovers of a download.</summary>
    [GeneratedRegex(@"^(\d+)(p|_hero|_logo|_icon)?\.(png|jpe?g|webp|json)(\.tmp)?$", RegexOptions.IgnoreCase)]
    private static partial Regex GridFile();

    /// <summary>What the restore changes in one Steam account. Reads files only; writes nothing.</summary>
    internal static UserPlan PlanUser(SteamUser user, IReadOnlySet<uint> recorded, string? selfExe, long now)
    {
        var plan = new UserPlan { User = user };

        // ---- shortcuts
        var shortcuts = ShortcutsFile.Load(user.ShortcutsPath); // empty when there is none
        var removed = new HashSet<uint>();
        foreach (var e in shortcuts.Entries.ToList())
        {
            if (!IsOurs(e, recorded, selfExe)) continue;
            removed.Add(ShortcutsFile.ShortIdOf(e));
            plan.Games.Add((e.GetString("AppName"), LauncherOf(e)));
            shortcuts.Remove(e);
        }
        var kept = shortcuts.Entries.Select(ShortcutsFile.ShortIdOf).ToHashSet();
        plan.KeptShortcuts = shortcuts.Entries.Count;
        if (plan.Games.Count > 0) plan.Shortcuts = shortcuts.Serialize();

        // The tool's games: the shortcuts removed now, the ones it kept images for (also shortcuts removed earlier),
        // and the ones in its own collections. A shortcut that stays is never one of them.
        var forget = new HashSet<uint>(removed);
        forget.UnionWith(recorded);

        // ---- collections
        if (File.Exists(user.CollectionsPath))
        {
            Collections? c = null;
            try { c = Collections.Parse(File.ReadAllText(user.CollectionsPath), now); }
            catch (JsonException) { }
            if (c is null) plan.Warnings.Add("Steam's collections file has an unexpected format, so collections are left alone.");
            else
            {
                forget.UnionWith(c.OwnCollectionGames());
                forget.ExceptWith(kept);
                plan.DeletedCollections.AddRange(c.DeleteAllOwn());
                plan.CleanedCollections.AddRange(c.ForgetGames(forget));
                if (c.Changed) plan.Collections = c.ToJson();
            }
        }
        forget.ExceptWith(kept);

        // ---- library images and icons
        if (Directory.Exists(user.GridDir))
            foreach (var f in Directory.EnumerateFiles(user.GridDir).Order(StringComparer.OrdinalIgnoreCase))
            {
                var m = GridFile().Match(Path.GetFileName(f));
                if (m.Success && uint.TryParse(m.Groups[1].Value, out var id) && forget.Contains(id)) plan.Images.Add(f);
            }

        // ---- Steam Store notes
        if (Directory.Exists(user.NotesDir))
            foreach (var f in Directory.EnumerateFiles(user.NotesDir, "notes_shortcut_*").Order(StringComparer.Ordinal))
            {
                if (f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                string text;
                try { text = File.ReadAllText(f); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { plan.Warnings.Add($"Could not read {f}: {ex.Message}"); continue; }
                switch (SteamNotes.RemoveOurNote(text, out var json))
                {
                    case SteamNotes.Removal.DeleteFile: plan.Notes.Add((f, null)); break;
                    case SteamNotes.Removal.Rewrite: plan.Notes.Add((f, json)); break;
                }
            }

        // ---- what an interrupted sync may have left next to Steam's files
        foreach (var dir in new[] { user.ConfigDir, Path.GetDirectoryName(user.CollectionsPath)!, user.NotesDir })
            if (Directory.Exists(dir)) plan.TempFiles.AddRange(Directory.EnumerateFiles(dir, "*.heroicsync.tmp"));
        return plan;
    }

    /// <summary>The launcher whose choice in the sync menu a tool shortcut follows; null when its link isn't known.</summary>
    internal static GameSource? SourceOf(KvNode entry, IReadOnlyDictionary<string, GameSource> epicRunBy)
    {
        if (ManagedShortcut.IdOf(entry.GetString("LaunchOptions")) is not { } id) return null;
        return epicRunBy.TryGetValue(id, out var runBy) ? runBy : LibraryGame.SourceOfId(id);
    }

    /// <summary>Which launcher runs the games bought on Epic that Heroic can't start itself, by <see cref="LibraryGame.Id"/>.</summary>
    internal static Dictionary<string, GameSource> EpicGamesRunElsewhere(HeroicInstall? heroic)
    {
        if (heroic is null || !File.Exists(heroic.LibraryCachePath)) return new();
        try
        {
            return EpicLibrary.FromHeroic(heroic.ReadLibrary(), null, _ => null, _ => null)
                .Where(g => g.Source != GameSource.Epic).ToDictionary(g => g.Id, g => g.Source);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>How many games of each launcher this tool has in Steam (a game in several Steam accounts counts once).</summary>
    internal static Dictionary<GameSource, int> CountGames(IEnumerable<SteamUser> users, RestoreOptions o) => users
        .SelectMany(u =>
        {
            var recorded = Recorded(u, o);
            return ShortcutsFile.Load(u.ShortcutsPath).Entries.Where(e => IsOurs(e, recorded, o.SelfExe));
        })
        .Select(e => (Id: ManagedShortcut.IdOf(e.GetString("LaunchOptions")), Source: SourceOf(e, o.EpicRunBy)))
        .Where(x => x.Source is not null).Distinct()
        .GroupBy(x => x.Source!.Value).ToDictionary(g => g.Key, g => g.Count());

    private static HashSet<uint> Recorded(SteamUser u, RestoreOptions o) =>
        StateDirs(o).SelectMany(d => ArtworkState.Load(d, u.AccountId).ShortcutIds()).ToHashSet();

    /// <summary>What removing the games of <see cref="RestoreOptions.Sources"/> changes in one Steam account. Writes nothing.</summary>
    internal static UserPlan PlanSources(SteamUser user, IReadOnlySet<uint> recorded, RestoreOptions o, long now)
    {
        var sources = o.Sources!;
        var plan = new UserPlan { User = user };
        var shortcuts = ShortcutsFile.Load(user.ShortcutsPath);
        var names = new List<string>();
        foreach (var e in shortcuts.Entries.ToList())
        {
            if (!IsOurs(e, recorded, o.SelfExe) || SourceOf(e, o.EpicRunBy) is not { } source) continue;
            bool boughtOnEpic = source != GameSource.Epic && LauncherOf(e) == LibraryGame.LauncherLabel(GameSource.Epic);
            if (!sources.Contains(source))
            {
                if (boughtOnEpic && sources.Contains(GameSource.Epic)) plan.KeptBoughtOnEpic++;
                continue;
            }
            names.Add(e.GetString("AppName"));
            plan.RemovedIds.Add(ShortcutsFile.ShortIdOf(e));
            plan.Games.Add((e.GetString("AppName"), LibraryGame.LauncherLabel(source) + (boughtOnEpic ? ", bought on Epic" : "")));
            shortcuts.Remove(e);
        }
        plan.KeptShortcuts = shortcuts.Entries.Count;
        if (plan.Games.Count == 0) return plan;
        plan.Shortcuts = shortcuts.Serialize();
        plan.RemovedIds.ExceptWith(shortcuts.Entries.Select(ShortcutsFile.ShortIdOf));

        if (File.Exists(user.CollectionsPath))
        {
            Collections? c = null;
            try { c = Collections.Parse(File.ReadAllText(user.CollectionsPath), now); }
            catch (JsonException) { }
            if (c is null) plan.Warnings.Add("Steam's collections file has an unexpected format, so collections are left alone.");
            else
            {
                var titles = sources.Select(SyncOptions.CollectionOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
                plan.DeletedCollections.AddRange(c.RemoveFromOwn(plan.RemovedIds, titles));
                plan.CleanedCollections.AddRange(c.ForgetGames(plan.RemovedIds));
                if (c.Changed) plan.Collections = c.ToJson();
            }
        }

        if (Directory.Exists(user.GridDir))
            foreach (var f in Directory.EnumerateFiles(user.GridDir).Order(StringComparer.OrdinalIgnoreCase))
            {
                var m = GridFile().Match(Path.GetFileName(f));
                if (m.Success && uint.TryParse(m.Groups[1].Value, out var id) && plan.RemovedIds.Contains(id)) plan.Images.Add(f);
            }

        // Notes files go by name: one that a game which stays uses too is kept.
        var keptNotes = shortcuts.Entries.Select(e => SteamNotes.FileName(e.GetString("AppName"))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in names.Select(SteamNotes.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !keptNotes.Contains(f)))
        {
            var path = Path.Combine(user.NotesDir, file);
            if (!File.Exists(path)) continue;
            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { plan.Warnings.Add($"Could not read {path}: {ex.Message}"); continue; }
            switch (SteamNotes.RemoveOurNote(text, out var json))
            {
                case SteamNotes.Removal.DeleteFile: plan.Notes.Add((path, null)); break;
                case SteamNotes.Removal.Rewrite: plan.Notes.Add((path, json)); break;
            }
        }
        return plan;
    }

    /// <summary>For "your ... games": "EA app", "Epic and GOG", "Ubisoft Connect, Epic and emulator".</summary>
    internal static string Describe(IReadOnlySet<GameSource> sources)
    {
        var names = SyncOptions.SourceOrder.Append(GameSource.Emulator).Where(sources.Contains)
            .Select(s => s switch { GameSource.Emulator => "emulator", GameSource.Epic => "Epic", _ => LibraryGame.LauncherLabel(s) }).ToList();
        return names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
    }

    /// <summary>Later syncs leave these launchers out, until they are picked again in the sync menu.</summary>
    private static void TurnOff(RestoreOptions o)
    {
        var settings = Settings.Load(o.StateDir);
        if (settings.Sources.Overlaps(o.Sources!))
        {
            settings.Sources = settings.Sources.Except(o.Sources!).ToHashSet();
            if (!settings.Save(o.StateDir)) return;
        }
        Ui.Info($"The next syncs leave {Describe(o.Sources!)} games out. To get them back, sync and pick them again.");
    }

    /// <summary>
    /// Everything in the tool's own folder except the program itself (exe, dll, pdb and SteamLibraryHub.* files):
    /// settings, records, caches, the log and the sync backups, whatever launcher they are for.
    /// </summary>
    internal static List<string> ToolFiles(string stateDir)
    {
        if (!Directory.Exists(stateDir)) return new();
        return Directory.EnumerateFiles(stateDir, "*", SearchOption.AllDirectories)
            .Where(f => !IsProgramFile(stateDir, f)).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool IsProgramFile(string stateDir, string file)
    {
        if (Path.GetExtension(file).ToLowerInvariant() is ".exe" or ".dll" or ".pdb") return true;
        bool topLevel = string.Equals(Path.GetFullPath(Path.GetDirectoryName(file)!), Path.GetFullPath(stateDir).TrimEnd('\\', '/'),
            StringComparison.OrdinalIgnoreCase);
        return topLevel && ProgramNames.Any(p => Path.GetFileName(file).StartsWith(p + ".", StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------ the command

    /// <summary>
    /// Shows what the restore removes, asks (when <paramref name="input"/> is given and --yes wasn't), then does it.
    /// Exit codes as for the sync: 0 done or nothing to do, 1 not done, 2 Steam open with --no-restart-steam,
    /// 3 Steam did not close.
    /// </summary>
    public static int Run(SteamInstall steam, IReadOnlyList<SteamUser> users, RestoreOptions o, TextReader? input)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        bool everything = o.Sources is null;
        string what = everything ? "restore" : "removal";
        List<UserPlan> PlanAll() => users
            .Select(u => everything ? PlanUser(u, Recorded(u, o), o.SelfExe, now) : PlanSources(u, Recorded(u, o), o, now)).ToList();
        List<string> AllToolFiles() => everything ? StateDirs(o).SelectMany(ToolFiles).ToList() : new();

        Ui.Section(everything ? "Removing everything this tool added" : $"Removing your {Describe(o.Sources!)} games from Steam");
        var plans = PlanAll();
        var toolFiles = AllToolFiles();
        foreach (var w in plans.SelectMany(p => p.Warnings)) Ui.Warn(w);
        int boughtOnEpic = plans.Sum(p => p.KeptBoughtOnEpic);
        void ExplainKept()
        {
            if (boughtOnEpic > 0) Ui.Info($"{boughtOnEpic} {(boughtOnEpic == 1 ? "game" : "games")} bought on Epic will stay: Ubisoft Connect or the EA app runs them, so they go with that launcher.");
        }
        if (plans.All(p => p.IsEmpty) && toolFiles.Count == 0)
        {
            if (!everything)
            {
                Ui.Ok($"This tool has no {Describe(o.Sources!)} games in Steam.");
                ExplainKept();
                if (!o.DryRun) TurnOff(o);
                return 0;
            }
            Ui.Ok("Nothing to remove: this tool left nothing in Steam or on this PC.");
            return 0;
        }
        Show(plans, toolFiles, StateDirs(o), everything);
        ExplainKept();

        if (o.DryRun) { Ui.Warn("Test run (--dry-run): nothing was changed."); return 0; }
        if (!o.Yes)
        {
            if (input is null)
            {
                Ui.Warn("Nothing was changed: add --yes to remove all of this without being asked.");
                return 1;
            }
            Console.WriteLine();
            Ui.Info(o.Backup ? $"A backup of every file that changes goes to {o.BackupDir} first." : "No backup is made (--no-backup).");
            if (!Ui.AskYesNo(input, Console.Out, everything ? "Remove all of this?" : "Remove these games from Steam?", defaultYes: false))
            {
                Ui.Ok("Nothing was changed.");
                return 0;
            }
        }

        // ---- Steam must be closed while its files change: it writes them back when it exits
        bool steamFiles = plans.Any(p => p.ChangesSteamFiles);
        bool steamWasRunning = steamFiles && o.SteamRunning();
        if (steamWasRunning)
        {
            if (!o.RestartSteam)
            {
                Ui.Error($"Steam is open. Close Steam and run the {what} again (or run it without --no-restart-steam).");
                return 2;
            }
            Ui.Info("Closing Steam while its files are changed. It starts again by itself at the end...");
            if (!steam.Shutdown(TimeSpan.FromSeconds(60)))
            {
                Ui.Error($"Steam did not close within a minute, so nothing was changed. Close Steam yourself and run the {what} again.");
                return 3;
            }
        }

        try
        {
            if (steamWasRunning) plans = PlanAll(); // start from the files Steam left when it closed
            toolFiles = AllToolFiles();

            Ui.Section(everything ? "Restoring Steam" : "Updating Steam");
            string? zip = null;
            if (o.Backup)
            {
                try { zip = WriteBackup(steam, plans, everything ? toolFiles : ChangedToolFiles(plans, o), o); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Ui.Error($"The backup could not be written ({ex.Message}), so nothing was changed. " +
                             "Free some space or pick another folder, or run with --no-backup.");
                    return 1;
                }
                Ui.Ok($"Backup of every file that changes: {zip}");
            }

            var failed = new List<string>();
            void Try(string path, Action action)
            {
                try { action(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed.Add($"{path}: {ex.Message}"); }
            }
            try
            {
                foreach (var p in plans)
                {
                    if (p.Shortcuts is { } vdf) Sync.WriteAtomic(p.User.ShortcutsPath, vdf);
                    if (p.Collections is { } json) Sync.WriteAtomic(p.User.CollectionsPath, Encoding.UTF8.GetBytes(json));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Ui.Error($"The {what} stopped: Steam's files could not be written ({ex.Message}).");
                if (zip is not null) Ui.Info($"The backup has every file as it was: {zip}");
                return 1;
            }
            foreach (var p in plans)
            {
                foreach (var (path, notes) in p.Notes)
                    Try(path, () => { if (notes is null) File.Delete(path); else Sync.WriteAtomic(path, Encoding.UTF8.GetBytes(notes)); });
                foreach (var f in p.Images.Concat(p.TempFiles)) Try(f, () => File.Delete(f));
            }
            Report(plans);

            if (!everything)
            {
                if (failed.Count == 0) // otherwise the restore still knows the images that are left
                    foreach (var p in plans.Where(p => p.RemovedIds.Count > 0))
                        foreach (var dir in StateDirs(o).Where(d => File.Exists(ArtworkFile(d, p.User))))
                            Try(ArtworkFile(dir, p.User), () => { var art = ArtworkState.Load(dir, p.User.AccountId); art.Forget(p.RemovedIds); art.Save(); });
                foreach (var f in failed) Ui.Warn($"Could not remove {f}");
                Console.WriteLine();
                Ui.Ok($"Done. Your {Describe(o.Sources!)} games are out of Steam. Nothing was uninstalled from this PC.");
                TurnOff(o);
                return failed.Count == 0 ? 0 : 1;
            }

            foreach (var f in toolFiles) Try(f, () => File.Delete(f));
            foreach (var dir in StateDirs(o)) RemoveEmptyFolders(dir);
            if (toolFiles.Count > 0) Ui.Ok($"The tool's files removed from this PC: {toolFiles.Count} (in {string.Join(" and ", StateDirs(o).Where(d => toolFiles.Any(f => IsIn(d, f))))}).");
            foreach (var f in failed) Ui.Warn($"Could not remove {f}");

            Console.WriteLine();
            Ui.Ok(failed.Count == 0 ? "All done. Steam is back as it was before this tool." : "Done, except for the files above. Close what uses them and run the restore again.");
            if (zip is not null) Ui.Info($"The backup is in {zip}: delete it once you're happy.");
            Ui.Info("Heroic, Ubisoft Connect, the EA app, your emulators and every game you installed are still on this PC;");
            Ui.Info("uninstall them from Windows Settings if you don't need them. The program itself is kept too:");
            Ui.Info($"delete it whenever you like ({o.SelfExe ?? "SteamLibraryHub.exe"}).");
            return failed.Count == 0 ? 0 : 1;
        }
        finally
        {
            if (steamWasRunning)
            {
                Ui.Info("Starting Steam again...");
                try { steam.Start(); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    Ui.Warn($"Could not start Steam again ({ex.Message}). Please start it yourself.");
                }
            }
        }
    }

    private static string ArtworkFile(string stateDir, SteamUser user) => Path.Combine(stateDir, $"artwork-{user.AccountId}.json");

    /// <summary>The tool's own files that removing one launcher's games changes, for the backup.</summary>
    private static List<string> ChangedToolFiles(List<UserPlan> plans, RestoreOptions o) => StateDirs(o)
        .SelectMany(d => plans.Where(p => p.RemovedIds.Count > 0).Select(p => ArtworkFile(d, p.User)))
        .Append(Path.Combine(o.StateDir, "settings.json")).Where(File.Exists).ToList();

    /// <summary>The tool's own folder, and the one it had under its old name.</summary>
    private static List<string> StateDirs(RestoreOptions o) => o.OldStateDir is null ? new() { o.StateDir } : new() { o.StateDir, o.OldStateDir };

    private static bool IsIn(string dir, string file) =>
        file.StartsWith(dir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void Show(List<UserPlan> plans, List<string> allToolFiles, List<string> stateDirs, bool everything)
    {
        foreach (var p in plans.Where(p => !p.IsEmpty))
        {
            Console.WriteLine($"  Steam account {p.User.AccountId}:");
            if (p.Games.Count > 0)
            {
                Console.WriteLine($"    Games to remove from Steam ({p.Games.Count}):");
                foreach (var (name, launcher) in p.Games.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
                    Console.WriteLine($"      x {name}{(launcher is "" or "Epic Games" ? "" : $"  [{launcher}]")}");
            }
            if (p.DeletedCollections.Count > 0) Console.WriteLine($"    Collections to delete: {string.Join(", ", p.DeletedCollections)}");
            if (p.CleanedCollections.Count > 0) Console.WriteLine($"    Your collections, kept, with only the tool's games taken out: {string.Join(", ", p.CleanedCollections)}");
            if (p.Images.Count > 0) Console.WriteLine($"    Library images and icons to delete: {p.Images.Count}");
            if (p.Notes.Count > 0) Console.WriteLine($"    \"Steam Store\" notes to remove: {p.Notes.Count} (your own notes stay)");
            if (p.KeptShortcuts > 0) Console.WriteLine($"    Not touched: {p.KeptShortcuts} non-Steam {(p.KeptShortcuts == 1 ? "game" : "games")} " +
                (everything ? "you added yourself or with another tool" : "of other launchers, or added by you or another tool"));
        }
        if (allToolFiles.Count > 0) Console.WriteLine("  This PC:");
        foreach (var stateDir in stateDirs)
        {
            var toolFiles = allToolFiles.Where(f => IsIn(stateDir, f)).ToList();
            if (toolFiles.Count == 0) continue;
            var top = toolFiles.Where(f => string.Equals(Path.GetDirectoryName(f), stateDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName).ToList();
            int backups = Directory.Exists(Path.Combine(stateDir, "backups")) ? Directory.GetDirectories(Path.Combine(stateDir, "backups")).Length : 0;
            int other = toolFiles.Count - top.Count - toolFiles.Count(f => f.StartsWith(Path.Combine(stateDir, "backups") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            var parts = top.Select(n => n!).ToList();
            if (backups > 0) parts.Add($"backups of {backups} {(backups == 1 ? "sync" : "syncs")}");
            if (other > 0) parts.Add($"{other} more {(other == 1 ? "file" : "files")}");
            Console.WriteLine($"    The tool's files to delete in {stateDir}: {string.Join(", ", parts)}");
        }
        int games = plans.Sum(p => p.Games.Count), collections = plans.Sum(p => p.DeletedCollections.Count),
            images = plans.Sum(p => p.Images.Count), notes = plans.Sum(p => p.Notes.Count);
        Ui.Ok($"To remove: {games} games, {collections} collections, {images} images, {notes} notes" +
              (allToolFiles.Count > 0 ? $", {allToolFiles.Count} files of the tool." : "."));
    }

    private static void Report(List<UserPlan> plans)
    {
        int games = plans.Sum(p => p.Games.Count), kept = plans.Sum(p => p.KeptShortcuts);
        if (games > 0) Ui.Ok($"Games removed from Steam: {games}" + (kept > 0 ? $" ({kept} other non-Steam {(kept == 1 ? "game stays" : "games stay")})." : "."));
        var deleted = plans.SelectMany(p => p.DeletedCollections).Distinct().ToList();
        var cleaned = plans.SelectMany(p => p.CleanedCollections).Distinct().ToList();
        if (deleted.Count > 0) Ui.Ok($"Collections deleted: {string.Join(", ", deleted)}.");
        if (cleaned.Count > 0) Ui.Ok($"Your collections kept, with only the tool's games taken out: {string.Join(", ", cleaned)}.");
        int images = plans.Sum(p => p.Images.Count), notes = plans.Sum(p => p.Notes.Count);
        if (images > 0) Ui.Ok($"Library images and icons deleted: {images}.");
        if (notes > 0) Ui.Ok($"\"Steam Store\" notes removed: {notes} (your own notes stay).");
    }

    /// <summary>One zip with every file that changes or is deleted, as it is now, and how to put it back.</summary>
    internal static string WriteBackup(SteamInstall steam, List<UserPlan> plans, List<string> toolFiles, RestoreOptions o)
    {
        Directory.CreateDirectory(o.BackupDir);
        var path = Path.Combine(o.BackupDir, $"Steam Library Hub backup {DateTime.Now:yyyy-MM-dd HH-mm-ss}.zip");
        var tmp = path + ".tmp";
        static string Entry(string root, string file) => Path.GetRelativePath(root, file).Replace('\\', '/');
        try
        {
            using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                foreach (var f in plans.SelectMany(p => p.Touched()).Distinct(StringComparer.OrdinalIgnoreCase))
                    zip.CreateEntryFromFile(f, "Steam/" + Entry(steam.RootDir, f));
                foreach (var f in toolFiles)
                    if (o.OldStateDir is { } old && IsIn(old, f)) zip.CreateEntryFromFile(f, OldName.Program + "/" + Entry(old, f));
                    else zip.CreateEntryFromFile(f, "SteamLibraryHub/" + Entry(o.StateDir, f));
                using var readme = new StreamWriter(zip.CreateEntry("How to undo.txt").Open(), new UTF8Encoding(false));
                readme.Write($"""
                    Steam Library Hub {AppInfo.Version}: backup made by the {(o.Sources is null ? "restore" : $"removal of your {Describe(o.Sources)} games")} on {DateTime.Now:yyyy-MM-dd HH:mm}.

                    This zip holds every file it changed or deleted, as it was just before.

                    To undo it:
                    1. Close Steam.
                    2. Copy the "Steam" folder of this zip over your Steam folder, replacing the files there:
                       {steam.RootDir}
                    3. Copy the "SteamLibraryHub" folder of this zip over:
                       {o.StateDir}
                       If the zip also has a "HeroicSteamSync" folder (the program's old name), copy it over the
                       folder of that name next to it.
                    4. Start Steam.

                    Or run the sync again{(o.Sources is null ? "" : " and pick the launcher")}: it adds your games back to Steam, with their images, collections and notes.

                    """.ReplaceLineEndings("\r\n"));
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return path;
    }

    /// <summary>Deletes the empty folders left in the tool's folder, and the folder itself when nothing is left in it.</summary>
    private static void RemoveEmptyFolders(string stateDir)
    {
        if (!Directory.Exists(stateDir)) return;
        foreach (var dir in Directory.EnumerateDirectories(stateDir, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).ToList())
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        try { if (!Directory.EnumerateFileSystemEntries(stateDir).Any()) Directory.Delete(stateDir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
