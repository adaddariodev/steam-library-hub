using HeroicSteamSync.Heroic;
using HeroicSteamSync.Steam;
using HeroicSteamSync.Vdf;

namespace HeroicSteamSync;

public sealed class SyncOptions
{
    public bool DryRun { get; init; }
    /// <summary>On by default: if Steam is open, close it cleanly, sync, and start it again.</summary>
    public bool RestartSteam { get; init; } = true;
    /// <summary>On by default: a note with the Steam Store link on every Epic game that is also sold on Steam.</summary>
    public bool StoreNotes { get; init; } = true;
    /// <summary>Tests replace the web lookups (GOG GamesDB, Steam Store search) with this.</summary>
    internal Func<string, CancellationToken, Task<string?>>? HttpGet { get; init; }
    public bool IncludeThirdParty { get; init; }
    public bool Prune { get; init; }
    public bool Artwork { get; init; } = true;
    /// <summary>Download every image the tool manages again, even when the source didn't change.</summary>
    public bool RedownloadImages { get; init; }
    /// <summary>The one collection listing all Epic games. Null = none.</summary>
    public string? CollectionName { get; init; } = "Epic Games";
    /// <summary>
    /// On by default: keep not-installed Epic games out of the user's dynamic collections named "Installed"
    /// (and put them back once installed).
    /// </summary>
    public bool HideUninstalledInInstalled { get; init; } = true;
    /// <summary>More collections of the user's to keep not-installed Epic games out of.</summary>
    public IReadOnlyList<string> HideUninstalledIn { get; init; } = Array.Empty<string>();
    public const string InstalledCollectionName = "Installed";
    public string BackupRoot { get; init; } = DefaultBackupRoot();
    /// <summary>Where the tool remembers which library images it wrote.</summary>
    public string StateDir { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeroicSteamSync");
    /// <summary>What shortcuts point at; null = Heroic's own format.</summary>
    public ShortcutTarget? Target { get; init; }

    public static string DefaultBackupRoot() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeroicSteamSync", "backups");
}

public sealed record SyncPlan(
    List<EpicGame> ToAdd,
    List<(EpicGame Game, string Reason)> Skipped,
    List<KvNode> ToRemove,
    List<(EpicGame Game, KvNode Entry)> Existing,
    List<(EpicGame Game, KvNode Entry)> ToUpdate);

public static class Sync
{
    /// <summary>Pure planning step: no file or network access, so it can be unit-tested.</summary>
    public static SyncPlan Plan(IEnumerable<EpicGame> library, ShortcutsFile shortcuts, SyncOptions o, ShortcutTarget target)
    {
        var toAdd = new List<EpicGame>();
        var skipped = new List<(EpicGame, string)>();
        var existing = new List<(EpicGame, KvNode)>();
        var owned = new HashSet<string>(StringComparer.Ordinal);

        foreach (var g in library.OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase))
        {
            if (g.IsDlc) continue; // DLC are installed with their game, not launched on their own
            if (!owned.Add(g.AppName)) continue;
            if (g.ThirdPartyManagedApp is not null && !o.IncludeThirdParty)
            {
                skipped.Add((g, $"needs the {g.ThirdPartyManagedApp} launcher (use --include-third-party to add anyway)"));
                continue;
            }

            var heroicEntry = shortcuts.Entries.FirstOrDefault(e =>
                HeroicInstall.IsHeroicShortcutFor(e.GetString("LaunchOptions"), g.AppName));
            if (heroicEntry is not null) { existing.Add((g, heroicEntry)); continue; }

            var epicEntry = shortcuts.Entries.FirstOrDefault(e =>
                HeroicInstall.IsEpicLauncherShortcutFor(e.GetString("Exe"), e.GetString("LaunchOptions"), g.AppName));
            if (epicEntry is not null)
            {
                skipped.Add((g, $"already in Steam as \"{epicEntry.GetString("AppName")}\" via the Epic launcher (e.g. from BoilR)"));
                continue;
            }
            toAdd.Add(g);
        }

        // Every run re-applies everything to the games already in Steam, as on the first sync: what they run,
        // their name (Epic's current title), overlay/controller switches and the id that follows from those.
        var toUpdate = existing.Where(x => ShortcutsFile.NeedsRefresh(x.Item2, x.Item1.Title, target.Exe, target.StartDir,
            target.LaunchOptionsFor(x.Item1.AppName))).ToList();

        var toRemove = new List<KvNode>();
        if (o.Prune)
        {
            foreach (var e in shortcuts.Entries)
            {
                var app = HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions"));
                if (app is not null && !owned.Contains(app)) toRemove.Add(e);
            }
        }
        return new SyncPlan(toAdd, skipped, toRemove, existing, toUpdate);
    }

    public static async Task<int> RunAsync(HeroicInstall heroic, SteamInstall steam, SteamUser user, SyncOptions o)
    {
        var target = o.Target ?? ShortcutTarget.DirectHeroic(heroic);
        var library = heroic.ReadLibrary();
        var games = library.Where(g => !g.IsDlc).ToList();

        // installed.json is updated the moment a game is installed (by Heroic or by us); Heroic's library cache only
        // when Heroic refreshes. Use the cache only if Legendary's list doesn't exist yet.
        var installedSet = File.Exists(heroic.InstalledJsonPath)
            ? heroic.ReadInstalled().Keys.ToHashSet(StringComparer.Ordinal)
            : games.Where(g => g.IsInstalled).Select(g => g.AppName).ToHashSet(StringComparer.Ordinal);

        Console.WriteLine($"Heroic library: {games.Count} games ({games.Count(g => installedSet.Contains(g.AppName))} installed), {library.Count - games.Count} DLC ignored.");
        Console.WriteLine($"Steam user: {user.AccountId}   shortcuts: {user.ShortcutsPath}");
        Console.WriteLine($"Shortcuts run: {target.Exe} {target.LaunchPrefix}...");

        var shortcuts = ShortcutsFile.Load(user.ShortcutsPath);
        var plan = Plan(library, shortcuts, o, target);

        foreach (var (g, reason) in plan.Skipped) Console.WriteLine($"  - skip {g.Title}: {reason}");
        foreach (var g in plan.ToAdd) Console.WriteLine($"  + add  {g.Title}{(installedSet.Contains(g.AppName) ? "" : "  (not installed)")}");
        foreach (var e in plan.ToRemove) Console.WriteLine($"  x remove {e.GetString("AppName")} (no longer in your Epic library)");
        foreach (var (g, e) in plan.ToUpdate) Console.WriteLine($"  ~ update {g.Title}{(e.GetString("AppName") != g.Title ? $" (was \"{e.GetString("AppName")}\")" : "")}");
        Console.WriteLine($"Already in Steam: {plan.Existing.Count} (to update: {plan.ToUpdate.Count}). To add: {plan.ToAdd.Count}. To remove: {plan.ToRemove.Count}.");

        if (o.DryRun) { Console.WriteLine("Dry run: nothing was changed."); return 0; }

        // ---- apply shortcut changes in memory
        var gridRenames = new List<(uint From, uint To)>();
        foreach (var (g, e) in plan.ToUpdate)
        {
            uint oldId = ShortcutsFile.ShortIdOf(e);
            ShortcutsFile.Refresh(e, g.Title, target.Exe, target.StartDir, target.LaunchOptionsFor(g.AppName));
            uint newId = ShortcutsFile.ShortIdOf(e);
            if (newId != oldId) gridRenames.Add((oldId, newId));
        }
        foreach (var g in plan.ToAdd)
            shortcuts.Add(ShortcutsFile.NewEntry(g.Title, target.Exe, target.StartDir, target.LaunchOptionsFor(g.AppName), icon: "", lastPlayTime: 0));
        foreach (var e in plan.ToRemove) shortcuts.Remove(e);
        bool shortcutsChange = plan.ToAdd.Count > 0 || plan.ToRemove.Count > 0 || plan.ToUpdate.Count > 0;

        var heroicEntries = shortcuts.Entries
            .Select(e => (Entry: e, App: HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions"))!))
            .Where(x => x.App is not null)
            .ToList();
        var allIds = heroicEntries.Select(x => ShortcutsFile.ShortIdOf(x.Entry)).Distinct().ToList();
        var installedIds = heroicEntries.Where(x => installedSet.Contains(x.App)).Select(x => ShortcutsFile.ShortIdOf(x.Entry)).Distinct().ToList();
        var notInstalledIds = allIds.Except(installedIds).ToList();

        // ---- collections (in memory)
        Collections? collections = null;
        bool anyHide = o.HideUninstalledInInstalled || o.HideUninstalledIn.Count > 0;
        if ((o.CollectionName is not null || anyHide) && File.Exists(user.CollectionsPath))
        {
            collections = Collections.Parse(File.ReadAllText(user.CollectionsPath), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (collections is null) Console.Error.WriteLine("Steam's collections file has an unexpected format; collections are left alone.");
        }
        if (collections is not null)
        {
            if (o.CollectionName is { } name)
            {
                collections.SetOwnCollection(name, allIds);
                // 0.2-0.4 also made these two; they are no longer wanted.
                collections.DeleteOwnCollection($"{name} - Installed");
                collections.DeleteOwnCollection($"{name} - Not installed");
            }
            if (o.HideUninstalledInInstalled)
            {
                int n = collections.SetExclusions(SyncOptions.InstalledCollectionName, notInstalledIds, allIds, dynamicOnly: true);
                if (n > 0)
                    Console.WriteLine($"\"{SyncOptions.InstalledCollectionName}\": {notInstalledIds.Count} not-installed Epic games kept out, {installedIds.Count} installed ones in.");
                else
                    Console.WriteLine($"No dynamic collection named \"{SyncOptions.InstalledCollectionName}\" in Steam. Create one (Steam: Collections > New dynamic collection, " +
                                      "filter Installed) and sync again to keep not-installed Epic games out of it.");
            }
            foreach (var hideIn in o.HideUninstalledIn)
                if (collections.SetExclusions(hideIn, notInstalledIds, allIds) == 0)
                    Console.Error.WriteLine($"No collection named \"{hideIn}\" found; existing ones: {string.Join(", ", collections.Names())}");
        }
        bool collectionChange = collections?.Changed == true;

        // ---- Steam must be closed while we write its files
        bool steamWasRunning = SteamInstall.IsRunning();
        if (steamWasRunning && (shortcutsChange || collectionChange))
        {
            if (!o.RestartSteam)
            {
                Console.Error.WriteLine("Steam is running. Steam overwrites these files when it exits, so close Steam first (or run without --no-restart-steam).");
                return 2;
            }
            Console.WriteLine("Steam is open: asking it to close (steam -shutdown), it will be started again at the end...");
            if (!steam.Shutdown(TimeSpan.FromSeconds(60)))
            {
                Console.Error.WriteLine("Steam did not close within 60 s. Nothing was changed. Close Steam yourself and run again.");
                return 3;
            }
        }

        var backupDir = Path.Combine(o.BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        if (shortcutsChange)
        {
            Backup(user.ShortcutsPath, backupDir);
            WriteAtomic(user.ShortcutsPath, shortcuts.Serialize());
            Console.WriteLine($"Wrote {user.ShortcutsPath} (backup in {backupDir}).");
        }
        var artState = ArtworkState.Load(o.StateDir, user.AccountId);
        if (gridRenames.Count > 0)
        {
            Console.WriteLine($"Moved images of {MoveGridImages(user.GridDir, gridRenames)} games to their new shortcut ids.");
            artState.Rename(gridRenames);
        }

        if (o.Artwork)
        {
            var byApp = games.GroupBy(g => g.AppName).ToDictionary(g => g.Key, g => g.First());
            using var art = new Artwork(user.GridDir, artState, o.RedownloadImages);
            var jobs = heroicEntries.Where(x => byApp.ContainsKey(x.App)).ToList();
            var results = new ArtworkResult();
            await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (x, ct) =>
            {
                var g = byApp[x.App];
                var r = await art.RefreshAsync(ShortcutsFile.ShortIdOf(x.Entry), g.ArtSquare, g.ArtCover, g.ArtLogo, ct);
                lock (results) results.Add(r);
            });
            artState.Save();
            Console.WriteLine($"Images: {results.Written} written, {results.Unchanged} already up to date, {results.KeptCustom} kept (changed by you in Steam), {results.Failed} failed.");
        }

        if (collectionChange)
        {
            Backup(user.CollectionsPath, backupDir);
            WriteAtomic(user.CollectionsPath, System.Text.Encoding.UTF8.GetBytes(collections!.ToJson()));
            Console.WriteLine("Collections updated.");
        }

        if (o.StoreNotes)
            await WriteStoreNotesAsync(user, heroicEntries, games, o);

        if (steamWasRunning && o.RestartSteam)
        {
            Console.WriteLine("Starting Steam again...");
            steam.Start();
        }
        Console.WriteLine("Done.");
        return 0;
    }

    /// <summary>
    /// Adds a "Steam Store" note with the store link to every Epic game that is also sold on Steam.
    /// Notes are separate files, so they are written whether or not anything else changed.
    /// </summary>
    private static async Task WriteStoreNotesAsync(SteamUser user, List<(KvNode Entry, string App)> heroicEntries,
        List<EpicGame> games, SyncOptions o)
    {
        var byApp = games.GroupBy(g => g.AppName).ToDictionary(g => g.Key, g => g.First());
        using var store = new SteamStore(o.StateDir, o.HttpGet);
        var found = new System.Collections.Concurrent.ConcurrentBag<(string ShortcutName, uint AppId)>();
        int notOnSteam = 0;
        var jobs = heroicEntries.Where(x => byApp.ContainsKey(x.App)).ToList();
        await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (x, ct) =>
        {
            var id = await store.ResolveAsync(x.App, byApp[x.App].Title, ct);
            if (id is uint appId) found.Add((x.Entry.GetString("AppName"), appId));
            else Interlocked.Increment(ref notOnSteam);
        });
        store.Save();

        Directory.CreateDirectory(user.NotesDir);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int written = 0, upToDate = 0, skipped = 0;
        foreach (var (name, appId) in found.OrderBy(f => f.ShortcutName, StringComparer.OrdinalIgnoreCase))
        {
            var path = Path.Combine(user.NotesDir, SteamNotes.FileName(name));
            string? existing = File.Exists(path) ? File.ReadAllText(path) : null;
            switch (SteamNotes.Apply(existing, appId, now, out var json))
            {
                case SteamNotes.Result.Write: WriteAtomic(path, System.Text.Encoding.UTF8.GetBytes(json!)); written++; break;
                case SteamNotes.Result.UpToDate: upToDate++; break;
                default: skipped++; Console.Error.WriteLine($"  ! notes file for \"{name}\" has an unknown format; left alone"); break;
            }
        }
        Console.WriteLine($"Steam Store notes: {written} written, {upToDate} already up to date, {notOnSteam} games not sold on Steam" +
                          (skipped > 0 ? $", {skipped} skipped (unreadable notes file)." : "."));
    }

    /// <summary>Renames grid images when a shortcut's id changed, so its artwork follows it. Never overwrites.</summary>
    internal static int MoveGridImages(string gridDir, IEnumerable<(uint From, uint To)> renames)
    {
        if (!Directory.Exists(gridDir)) return 0;
        int moved = 0;
        foreach (var (from, to) in renames)
        {
            bool any = false;
            foreach (var suffix in new[] { "p", "", "_hero", "_logo" })
                foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
                {
                    var src = Path.Combine(gridDir, $"{from}{suffix}{ext}");
                    var dst = Path.Combine(gridDir, $"{to}{suffix}{ext}");
                    if (!File.Exists(src) || Artwork.Exists(gridDir, $"{to}{suffix}")) continue;
                    File.Move(src, dst);
                    any = true;
                }
            if (any) moved++;
        }
        return moved;
    }

    private static void Backup(string path, string backupDir)
    {
        if (!File.Exists(path)) return;
        Directory.CreateDirectory(backupDir);
        File.Copy(path, Path.Combine(backupDir, Path.GetFileName(path)), overwrite: true);
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".heroicsync.tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }
}
