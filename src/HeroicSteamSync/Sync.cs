using HeroicSteamSync.Heroic;
using HeroicSteamSync.Steam;
using HeroicSteamSync.Vdf;

namespace HeroicSteamSync;

public sealed class SyncOptions
{
    public bool DryRun { get; init; }
    public bool RestartSteam { get; init; }
    public bool IncludeThirdParty { get; init; }
    public bool Prune { get; init; }
    public bool Artwork { get; init; } = true;
    /// <summary>Base name of our collections: "&lt;name&gt;", "&lt;name&gt; - Installed", "&lt;name&gt; - Not installed". Null = none.</summary>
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
    List<KvNode> ToRetarget);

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

        // Shortcuts of ours (or Heroic's) that point at something else than the chosen target.
        var toRetarget = existing
            .Select(x => x.Item2)
            .Where(e => e.GetString("Exe") != target.Exe ||
                        e.GetString("LaunchOptions") != target.LaunchOptionsFor(HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions"))!))
            .ToList();

        var toRemove = new List<KvNode>();
        if (o.Prune)
        {
            foreach (var e in shortcuts.Entries)
            {
                var app = HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions"));
                if (app is not null && !owned.Contains(app)) toRemove.Add(e);
            }
        }
        return new SyncPlan(toAdd, skipped, toRemove, existing, toRetarget);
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
        Console.WriteLine($"Already in Steam: {plan.Existing.Count} (to update: {plan.ToRetarget.Count}). To add: {plan.ToAdd.Count}. To remove: {plan.ToRemove.Count}.");

        if (o.DryRun) { Console.WriteLine("Dry run: nothing was changed."); return 0; }

        // ---- apply shortcut changes in memory
        var gridRenames = new List<(uint From, uint To)>();
        foreach (var e in plan.ToRetarget)
        {
            uint oldId = ShortcutsFile.ShortIdOf(e);
            var app = HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions"))!;
            ShortcutsFile.Retarget(e, target.Exe, target.StartDir, target.LaunchOptionsFor(app));
            gridRenames.Add((oldId, ShortcutsFile.ShortIdOf(e)));
        }
        foreach (var g in plan.ToAdd)
            shortcuts.Add(ShortcutsFile.NewEntry(g.Title, target.Exe, target.StartDir, target.LaunchOptionsFor(g.AppName), icon: "", lastPlayTime: 0));
        foreach (var e in plan.ToRemove) shortcuts.Remove(e);
        bool shortcutsChange = plan.ToAdd.Count > 0 || plan.ToRemove.Count > 0 || plan.ToRetarget.Count > 0;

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
                collections.SetOwnCollection($"{name} - Installed", installedIds);
                collections.SetOwnCollection($"{name} - Not installed", notInstalledIds);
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
                Console.Error.WriteLine("Steam is running. Steam overwrites these files when it exits, so close Steam first, or run again with --restart-steam.");
                return 2;
            }
            Console.WriteLine("Asking Steam to close (steam -shutdown)...");
            if (!steam.Shutdown(TimeSpan.FromSeconds(30)))
            {
                Console.Error.WriteLine("Steam did not close within 30 s. Nothing was changed. Close Steam yourself and run again.");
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
        if (gridRenames.Count > 0)
            Console.WriteLine($"Moved images of {MoveGridImages(user.GridDir, gridRenames)} games to their new shortcut ids.");

        if (o.Artwork)
        {
            var byApp = games.GroupBy(g => g.AppName).ToDictionary(g => g.Key, g => g.First());
            using var art = new Artwork(user.GridDir);
            int images = 0;
            foreach (var (entry, app) in heroicEntries)
            {
                if (!byApp.TryGetValue(app, out var g)) continue;
                images += await art.EnsureAsync(ShortcutsFile.ShortIdOf(entry), g.ArtSquare, g.ArtCover, g.ArtLogo, CancellationToken.None);
            }
            Console.WriteLine($"Images written: {images}.");
        }

        if (collectionChange)
        {
            Backup(user.CollectionsPath, backupDir);
            WriteAtomic(user.CollectionsPath, System.Text.Encoding.UTF8.GetBytes(collections!.ToJson()));
            Console.WriteLine($"Collections updated: {installedIds.Count} installed, {notInstalledIds.Count} not installed.");
        }

        if (steamWasRunning && o.RestartSteam)
        {
            Console.WriteLine("Starting Steam again...");
            steam.Start();
        }
        Console.WriteLine("Done.");
        return 0;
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
