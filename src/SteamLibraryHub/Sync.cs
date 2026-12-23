using SteamLibraryHub.Emulation;
using SteamLibraryHub.Heroic;
using SteamLibraryHub.Library;
using SteamLibraryHub.Steam;
using SteamLibraryHub.Vdf;

namespace SteamLibraryHub;

public sealed class SyncOptions
{
    public bool DryRun { get; init; }
    /// <summary>On by default: if Steam is open, close it cleanly, sync, and start it again.</summary>
    public bool RestartSteam { get; init; } = true;
    /// <summary>On by default: a note with the Steam Store link on every synced game (a store search when it isn't found).</summary>
    public bool StoreNotes { get; init; } = true;
    /// <summary>Tests replace the web lookups (GOG GamesDB, Steam Store search, Steam Web API) with this.</summary>
    internal Func<string, CancellationToken, Task<string?>>? HttpGet { get; init; }
    /// <summary>Tests replace the Ubisoft Connect / EA app scans with this (sources picked, Ubisoft ids already in Epic).</summary>
    internal Func<IReadOnlySet<GameSource>, IReadOnlySet<string>, List<LibraryGame>>? ScanLaunchers { get; init; }

    /// <summary>Tests replace the check for an open Steam with this, so they also run on a PC where Steam is open.</summary>
    internal Func<bool> SteamRunning { get; init; } = SteamInstall.IsRunning;

    /// <summary>The launchers to sync (the menu's choices). Shortcuts of the other launchers are left as they are.</summary>
    public IReadOnlySet<GameSource> Sources { get; init; } = AllSources;
    public static readonly IReadOnlySet<GameSource> AllSources = new HashSet<GameSource> { GameSource.Ubisoft, GameSource.EA, GameSource.Epic, GameSource.Gog };
    /// <summary>The launchers in the order the menu, the launcher check and the messages list them.</summary>
    public static readonly IReadOnlyList<GameSource> SourceOrder = new[] { GameSource.Ubisoft, GameSource.EA, GameSource.Epic, GameSource.Gog };
    /// <summary>
    /// One copy of each game: leave out games you have on Steam, and keep one shortcut for a game you have in
    /// several launchers. Off = every copy from every launcher.
    /// </summary>
    public bool OneCopy { get; init; }
    /// <summary>Steam Web API key: makes "games you have on Steam" your whole Steam library instead of what this PC knows.</summary>
    public string? SteamApiKey { get; init; }
    /// <summary>Also add apps (Discord, ...) that are in your Epic library. Off: they are left out and their shortcuts removed.</summary>
    public bool IncludeApps { get; init; }

    public bool Prune { get; init; }
    public bool Artwork { get; init; } = true;
    /// <summary>Download every image the tool manages again, even when the source didn't change.</summary>
    public bool RedownloadImages { get; init; }
    /// <summary>The one collection listing all Epic games. Null = none, and none for the two launchers below.</summary>
    public string? CollectionName { get; init; } = "Epic Games";
    /// <summary>
    /// On by default: a dynamic collection with only the games of your Steam account (every non-Steam shortcut taken
    /// out), refreshed on every sync.
    /// </summary>
    public bool SteamOnlyCollection { get; init; } = true;
    public const string SteamOnlyCollectionName = "Steam";
    /// <summary>On by default (with <see cref="Artwork"/>): the game's Steam icon on its shortcut, for the library list.</summary>
    public bool Icons { get; init; } = true;
    public const string UbisoftCollectionName = "Ubisoft";
    public const string EaCollectionName = "EA";
    public const string GogCollectionName = "GOG";
    public const string EmulatorCollectionName = "Emulator";
    /// <summary>The collection with a launcher's games; null for Epic, whose collection also has the Epic games other launchers run.</summary>
    public static string? CollectionOf(GameSource s) => s switch
    {
        GameSource.Ubisoft => UbisoftCollectionName,
        GameSource.EA => EaCollectionName,
        GameSource.Gog => GogCollectionName,
        GameSource.Emulator => EmulatorCollectionName,
        _ => null,
    };

    /// <summary>The folders with your ROMs, for emulator games (<see cref="GameSource.Emulator"/> in <see cref="Sources"/>).</summary>
    public IReadOnlyList<string> RomFolders { get; init; } = Array.Empty<string>();
    /// <summary>More folders to look for emulators in, before the usual places on this PC.</summary>
    public IReadOnlyList<string> EmulatorFolders { get; init; } = Array.Empty<string>();
    /// <summary>SteamGridDB API key: covers, banners, logos and icons for emulator games. Null: only Steam's images, for games sold there.</summary>
    public string? SteamGridDbKey { get; init; }
    /// <summary>The emulator games, when the menu already scanned for them; null = scan during the sync.</summary>
    internal EmulatorLibrary? Emulators { get; init; }
    /// <summary>Tests turn off the search of this PC for emulators (only <see cref="EmulatorFolders"/> and the ROM folders' neighbours).</summary>
    internal bool SearchPcForEmulators { get; init; } = true;
    /// <summary>Tests answer SteamGridDB's requests with this.</summary>
    internal HttpMessageHandler? SteamGridDbHandler { get; init; }
    /// <summary>
    /// On by default: keep not-installed games out of the user's dynamic collections named "Installed"
    /// (and put them back once installed).
    /// </summary>
    public bool HideUninstalledInInstalled { get; init; } = true;
    /// <summary>More collections of the user's to keep not-installed games out of.</summary>
    public IReadOnlyList<string> HideUninstalledIn { get; init; } = Array.Empty<string>();
    public const string InstalledCollectionName = "Installed";
    public string BackupRoot { get; init; } = DefaultBackupRoot();
    /// <summary>Where the tool remembers which library images it wrote, the Steam ids it found and the menu choices.</summary>
    public string StateDir { get; init; } = DefaultStateDir();
    /// <summary>What Epic and GOG shortcuts point at; null = Heroic's own format.</summary>
    public ShortcutTarget? Target { get; init; }
    /// <summary>What Ubisoft Connect / EA app shortcuts point at; null = <see cref="Target"/>.</summary>
    public ShortcutTarget? UrlTarget { get; init; }

    public static string DefaultStateDir() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamLibraryHub");
    public static string DefaultBackupRoot() => Path.Combine(DefaultStateDir(), "backups");
}

public sealed record SyncPlan(
    List<LibraryGame> ToAdd,
    List<(LibraryGame Game, string Reason)> Skipped,
    List<(KvNode Entry, string Reason)> ToRemove,
    List<(LibraryGame Game, KvNode Entry)> Existing,
    List<(LibraryGame Game, KvNode Entry)> ToUpdate,
    Dictionary<string, string> Names)
{
    /// <summary>Games that are in Steam through a shortcut you or another tool made: only put in their collection.</summary>
    public List<(LibraryGame Game, KvNode Entry)> Present { get; init; } = new();

    /// <summary>The name the game's shortcut gets: its title, plus the store when two launchers have the same game.</summary>
    public string NameOf(LibraryGame g) => Names.TryGetValue(g.Id, out var n) ? n : g.Title;
}

public static class Sync
{
    /// <summary>
    /// Which copy of a game keeps the plain name (and wins "one copy" after installed and already synced copies).
    /// GOG and emulator games come last, so adding them never renames (and re-ids) a shortcut an earlier sync made.
    /// </summary>
    private static int StoreOrder(LibraryGame g) => g.FromEpic ? 0 : g.Source switch
    {
        GameSource.Epic => 0, GameSource.Ubisoft => 1, GameSource.EA => 2, GameSource.Gog => 3, _ => 4,
    };

    /// <summary>
    /// Pure planning step: no file or network access, so it can be unit-tested.
    /// <paramref name="steamIds"/>: Steam app id per <see cref="LibraryGame.Id"/>; <paramref name="ownedOnSteam"/>: the
    /// Steam games you have. Both are only used with <see cref="SyncOptions.OneCopy"/>.
    /// <paramref name="ownedUnknown"/>: launchers whose list of owned games couldn't be read; nothing is pruned there.
    /// <paramref name="emulatorRoms"/>: every game file in your ROM folders (also those without an emulator). An emulator
    /// shortcut for any other file is removed, even without <see cref="SyncOptions.Prune"/>: its file was deleted or
    /// moved, or isn't in your ROM folders any more. Null (or emulators in <paramref name="ownedUnknown"/>): none is removed.
    /// </summary>
    public static SyncPlan Plan(IEnumerable<LibraryGame> library, ShortcutsFile shortcuts, SyncOptions o, ShortcutTarget target,
        IReadOnlyDictionary<string, uint>? steamIds = null, IReadOnlySet<uint>? ownedOnSteam = null,
        IReadOnlySet<GameSource>? ownedUnknown = null, IReadOnlySet<string>? emulatorRoms = null)
    {
        var urlTarget = o.UrlTarget ?? target;
        ShortcutTarget TargetFor(LibraryGame g) => g.ViaHeroic ? target : urlTarget;

        var managed = new Dictionary<string, KvNode>(StringComparer.Ordinal);
        foreach (var e in shortcuts.Entries)
            if (ManagedShortcut.IdOf(e.GetString("LaunchOptions")) is { } id) managed.TryAdd(id, e);

        var games = library.GroupBy(g => g.Id).Select(g => g.First())
            .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ThenBy(StoreOrder).ToList();
        var byId = games.ToDictionary(g => g.Id);

        var keep = new List<(LibraryGame Game, KvNode? Entry)>();          // to add (no entry yet) or already in Steam
        var present = new List<(LibraryGame Game, KvNode Entry)>();         // in Steam through another tool or by hand
        var skipped = new List<(LibraryGame, string)>();
        var toRemove = new List<(KvNode Entry, string Reason)>();
        var accounted = new HashSet<KvNode>(ReferenceEqualityComparer.Instance);

        foreach (var g in games)
        {
            if (!o.Sources.Contains(g.Source)) continue; // launcher not picked: its shortcuts stay as they are
            KvNode? entry = null;
            if (!managed.TryGetValue(g.Id, out entry))
                foreach (var former in g.FormerIds)
                    if (managed.TryGetValue(former, out entry)) break;
            if (entry is not null) accounted.Add(entry);

            if (g.IsApp && !o.IncludeApps)
            {
                if (entry is not null) toRemove.Add((entry, "an app, not a game"));
                else skipped.Add((g, "an app, not a game (use --include-apps to add apps too)"));
                continue;
            }
            if (g.UnsupportedLauncher is { } launcher)
            {
                skipped.Add((g, $"needs the {launcher} launcher, which this tool can't start"));
                continue;
            }
            if (entry is not null) { keep.Add((g, entry)); continue; }

            if (OtherShortcutFor(g, shortcuts.Entries) is { } other)
            {
                accounted.Add(other.Entry);
                present.Add((g, other.Entry));
                skipped.Add((g, $"already in Steam as \"{other.Entry.GetString("AppName")}\"{other.How}"));
                continue;
            }
            keep.Add((g, null));
        }

        if (o.OneCopy) ApplyOneCopy(keep, present, shortcuts, accounted, skipped, toRemove,
            steamIds ?? new Dictionary<string, uint>(), ownedOnSteam ?? new HashSet<uint>());

        if (emulatorRoms is not null && o.Sources.Contains(GameSource.Emulator) && ownedUnknown?.Contains(GameSource.Emulator) != true)
        {
            const string Prefix = "emulator:";
            foreach (var (id, e) in managed)
            {
                if (accounted.Contains(e) || byId.ContainsKey(id) || !id.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                if (emulatorRoms.Contains(id[Prefix.Length..])) continue; // still there, its system just has no emulator now
                accounted.Add(e);
                toRemove.Add((e, "its file is no longer in your ROM folders"));
            }
        }

        if (o.Prune)
        {
            foreach (var (id, e) in managed)
            {
                if (accounted.Contains(e) || byId.ContainsKey(id)) continue;
                if (id.StartsWith("emulator:", StringComparison.Ordinal)) continue; // handled above
                var source = LibraryGame.SourceOfId(id);
                if (!o.Sources.Contains(source) || ownedUnknown?.Contains(source) == true) continue;
                toRemove.Add((e, source == GameSource.Epic ? "no longer in your Epic library"
                    : $"no longer in your {LibraryGame.LauncherLabel(source)} library"));
            }
        }

        // Shortcut names. Two launchers' copies of one game would get the same name, and with the same program that
        // means the same Steam id: the second and later copies get the store in brackets.
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in keep.Select(k => k.Game).GroupBy(g => SteamStore.Normalize(g.Title)))
        {
            var ordered = group.OrderBy(StoreOrder).ThenBy(g => g.Title, StringComparer.Ordinal).ToList();
            bool clash = ordered.Count > 1 && ordered.Select(g => g.StoreLabel).Distinct().Count() > 1;
            for (int i = 0; i < ordered.Count; i++)
                names[ordered[i].Id] = clash && i > 0 && ordered[i].StoreLabel != ordered[0].StoreLabel
                    ? $"{ordered[i].Title} ({ordered[i].StoreLabel})" : ordered[i].Title;
        }

        var toAdd = keep.Where(k => k.Entry is null).Select(k => k.Game).ToList();
        var existing = keep.Where(k => k.Entry is not null).Select(k => (k.Game, k.Entry!)).ToList();
        // Every run re-applies everything to the games already in Steam, as on the first sync: what they run,
        // their name, overlay/controller switches and the id that follows from those.
        var toUpdate = existing.Where(x =>
        {
            var t = TargetFor(x.Game);
            return ShortcutsFile.NeedsRefresh(x.Item2, names[x.Game.Id], t.Exe, t.StartDir, t.LaunchOptionsForUrl(x.Game.LaunchUrl));
        }).ToList();
        return new SyncPlan(toAdd, skipped, toRemove, existing, toUpdate, names) { Present = present };
    }

    /// <summary>
    /// "Only games I don't have on Steam": drops games you have on Steam, then keeps one copy of each game across
    /// launchers. Copies are the same game when they have the same Steam id or the same title (letters and digits).
    /// A copy already in Steam some other way wins; otherwise an installed copy, then one already synced, then Epic,
    /// Ubisoft Connect, EA app in that order. Copies that lose are skipped, or removed if the tool had added them.
    /// </summary>
    private static void ApplyOneCopy(List<(LibraryGame Game, KvNode? Entry)> keep, List<(LibraryGame Game, KvNode Entry)> present,
        ShortcutsFile shortcuts, HashSet<KvNode> accounted, List<(LibraryGame, string)> skipped, List<(KvNode, string)> toRemove,
        IReadOnlyDictionary<string, uint> steamIds, IReadOnlySet<uint> owned)
    {
        void Drop((LibraryGame Game, KvNode? Entry) k, string reason)
        {
            keep.Remove(k);
            if (k.Entry is not null) toRemove.Add((k.Entry, reason)); else skipped.Add((k.Game, reason));
        }

        // Emulator games are never "the same game" as a launcher's or a Steam game: they all stay.
        foreach (var k in keep.ToList())
            if (k.Game.Source != GameSource.Emulator && steamIds.TryGetValue(k.Game.Id, out var sid) && owned.Contains(sid))
                Drop(k, "you have it on Steam");

        // Union-find over "same game" keys.
        var items = new List<(List<string> Keys, (LibraryGame Game, KvNode? Entry)? Keep, string? PresentAs)>();
        List<string> KeysOf(LibraryGame? g, params string[] names)
        {
            var keys = names.Select(SteamStore.Normalize).Where(n => n.Length > 0).Select(n => "t:" + n).ToList();
            if (g is not null && steamIds.TryGetValue(g.Id, out var sid)) keys.Add("s:" + sid);
            return keys;
        }
        foreach (var k in keep.Where(k => k.Game.Source != GameSource.Emulator)) items.Add((KeysOf(k.Game, k.Game.Title), k, null));
        foreach (var (g, e) in present.Where(p => p.Game.Source != GameSource.Emulator))
            items.Add((KeysOf(g, g.Title, e.GetString("AppName")), null, e.GetString("AppName")));
        var removing = toRemove.Select(r => r.Item1).ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var e in shortcuts.Entries)
            if (!accounted.Contains(e) && !removing.Contains(e) && !keep.Any(k => ReferenceEquals(k.Entry, e)))
                items.Add((KeysOf(null, e.GetString("AppName")), null, e.GetString("AppName")));

        var parent = Enumerable.Range(0, items.Count).ToArray();
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        var firstWithKey = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < items.Count; i++)
            foreach (var key in items[i].Keys)
                if (firstWithKey.TryGetValue(key, out var j)) parent[Find(i)] = Find(j);
                else firstWithKey[key] = i;

        foreach (var group in Enumerable.Range(0, items.Count).GroupBy(Find).Select(g => g.Select(i => items[i]).ToList()))
        {
            var copies = group.Where(x => x.Keep is not null).Select(x => x.Keep!.Value).ToList();
            if (copies.Count == 0 || group.Count == 1) continue;
            var alreadyIn = group.FirstOrDefault(x => x.PresentAs is not null).PresentAs;
            var winner = alreadyIn is not null ? ((LibraryGame, KvNode?)?)null
                : copies.OrderByDescending(c => c.Game.IsInstalled).ThenByDescending(c => c.Entry is not null)
                    .ThenBy(c => StoreOrder(c.Game)).ThenBy(c => c.Game.Title, StringComparer.Ordinal).First();
            foreach (var c in copies)
            {
                if (winner is { } w && ReferenceEquals(w.Item1, c.Game)) continue;
                Drop(c, alreadyIn is not null ? $"already in Steam as \"{alreadyIn}\"" : $"you also have it from {winner!.Value.Item1.StoreLabel}");
            }
        }
    }

    /// <summary>A shortcut for this game that another tool or the user made (so the tool doesn't add a second one).</summary>
    private static (KvNode Entry, string How)? OtherShortcutFor(LibraryGame g, IReadOnlyList<KvNode> entries)
    {
        foreach (var e in entries)
        {
            string exe = e.GetString("Exe"), lo = e.GetString("LaunchOptions");
            if (ManagedShortcut.IdOf(lo) is not null) continue;
            if (g.Source == GameSource.Emulator)
            {
                if (lo.Contains(g.Key, StringComparison.OrdinalIgnoreCase)) return (e, ", a shortcut to its file (e.g. from Steam ROM Manager)");
                continue;
            }
            if (g.FromEpic && HeroicInstall.IsEpicLauncherShortcutFor(exe, lo, g.Key))
                return (e, " via the Epic launcher (e.g. from BoilR)");
            if (!g.FromEpic && g.Source == GameSource.Ubisoft && ManagedShortcut.IsOtherUbisoftShortcutFor(exe, lo, g.Key))
                return (e, " via Ubisoft Connect");
            if (g.Source == GameSource.Gog && ManagedShortcut.IsGogGalaxyShortcutFor(exe, lo, g.Key))
                return (e, " via GOG Galaxy");
            if (g.InstallDir is { Length: > 0 } dir && (IsInside(exe, dir) || IsInside(e.GetString("StartDir"), dir)))
                return (e, ", a shortcut to its game folder");
        }
        return null;
    }

    internal static bool IsInside(string path, string dir)
    {
        path = path.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
        dir = dir.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
        if (path.Length == 0 || dir.Length < 3) return false;
        return path.Equals(dir, StringComparison.OrdinalIgnoreCase) || path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Your games from the launchers: Epic (Heroic), GOG (Heroic), plus Ubisoft Connect and EA app scans for the picked
    /// ones, and the emulator games in your ROM folders when they are picked (<paramref name="emulators"/>, null otherwise).
    /// </summary>
    internal static List<LibraryGame> ReadLibrary(HeroicInstall? heroic, SyncOptions o, Func<string, CancellationToken, Task<string?>> httpGet,
        out string summary, out HashSet<GameSource> ownedUnknown) => ReadLibrary(heroic, o, httpGet, out summary, out ownedUnknown, out _);

    internal static List<LibraryGame> ReadLibrary(HeroicInstall? heroic, SyncOptions o, Func<string, CancellationToken, Task<string?>> httpGet,
        out string summary, out HashSet<GameSource> ownedUnknown, out EmulatorLibrary? emulators)
    {
        ownedUnknown = new HashSet<GameSource>();
        var lines = new List<string>();
        var library = new List<LibraryGame>();
        var epicUbisoftIds = new HashSet<string>(StringComparer.Ordinal);
        if (heroic is not null && o.Sources.Contains(GameSource.Epic) && !File.Exists(heroic.LibraryCachePath))
        {
            // Heroic signed in to GOG only, for example: nothing to read, and nothing is pruned
            ownedUnknown.Add(GameSource.Epic);
            lines.Add("Epic library (Heroic): not found. Open Heroic, sign in to Epic Games (Log in > Epic Games), wait for your games, then sync again.");
        }
        if (heroic is not null && File.Exists(heroic.LibraryCachePath))
        {
            var raw = heroic.ReadLibrary();
            var meta = new Dictionary<string, EpicMetadata?>(StringComparer.Ordinal);
            EpicMetadata? Meta(string app) => meta.TryGetValue(app, out var m) ? m : meta[app] = heroic.ReadMetadata(app);
            var installed = File.Exists(heroic.InstalledJsonPath)
                ? heroic.ReadInstalled().ToDictionary(k => k.Key, v => v.Value.InstallPath, StringComparer.Ordinal) : null;
            var epic = EpicLibrary.FromHeroic(raw, installed, Meta, UbisoftLibrary.InstallDirOf);
            epicUbisoftIds = EpicLibrary.UbisoftIdsOf(raw, Meta);
            library.AddRange(epic);
            var native = epic.Where(g => g.Source == GameSource.Epic).ToList();
            lines.Add($"Epic library (Heroic): {native.Count(g => !g.IsApp)} games ({native.Count(g => g.IsInstalled && !g.IsApp)} installed)" +
                      $"{(native.Any(g => g.IsApp) ? $", {native.Count(g => g.IsApp)} apps" : "")}" +
                      $"{(epic.Count > native.Count ? $", {epic.Count - native.Count} run by Ubisoft Connect / the EA app" : "")}" +
                      $", {raw.Count(g => g.IsDlc)} DLC ignored.");
        }
        if (o.Sources.Contains(GameSource.Gog))
        {
            if (heroic is not null && File.Exists(heroic.GogLibraryPath))
            {
                var raw = heroic.ReadGogLibrary();
                var gog = GogLibrary.FromHeroic(raw, heroic.ReadGogInstalled());
                library.AddRange(gog);
                int dlc = raw.Count(g => g.IsDlc && g.AppName != HeroicInstall.GogRedistAppName);
                lines.Add($"GOG library (Heroic): {gog.Count} games ({gog.Count(g => g.IsInstalled)} installed)" +
                          (dlc > 0 ? $", {dlc} DLC ignored." : "."));
            }
            else
            {
                ownedUnknown.Add(GameSource.Gog); // nothing is pruned
                lines.Add(heroic is null ? "GOG library: Heroic isn't installed, so no GOG games were found."
                    : "GOG library (Heroic): not found. Open Heroic, sign in to GOG (Log in > GOG), wait for your games, then sync again.");
            }
        }
        var others = o.ScanLaunchers is { } scan ? scan(o.Sources, epicUbisoftIds) : DefaultScan(o, epicUbisoftIds, httpGet, ownedUnknown);
        library.AddRange(others);
        foreach (var s in new[] { GameSource.Ubisoft, GameSource.EA })
            if (o.Sources.Contains(s))
                lines.Add($"{LibraryGame.LauncherLabel(s)}: {others.Count(g => g.Source == s)} games ({others.Count(g => g.Source == s && g.IsInstalled)} installed)." +
                          (ownedUnknown.Contains(s) ? $" Only installed games were found: open {(s == GameSource.EA ? "the EA app" : "Ubisoft Connect")}, " +
                                                      "sign in, wait for your library to show, then sync again to add the others." : ""));
        emulators = null;
        if (o.Sources.Contains(GameSource.Emulator))
        {
            emulators = o.Emulators ?? EmulatorLibrary.Read(o.RomFolders, o.EmulatorFolders, o.SearchPcForEmulators);
            library.AddRange(emulators.Games);
            lines.AddRange(emulators.Lines);
            if (!emulators.Complete) ownedUnknown.Add(GameSource.Emulator);
        }
        summary = string.Join(Environment.NewLine, lines);
        return library;
    }

    private static List<LibraryGame> DefaultScan(SyncOptions o, IReadOnlySet<string> ubisoftIdsInEpic,
        Func<string, CancellationToken, Task<string?>> httpGet, HashSet<GameSource> ownedUnknown)
    {
        var list = new List<LibraryGame>();
        if (o.Sources.Contains(GameSource.Ubisoft))
        {
            list.AddRange(UbisoftLibrary.Scan(out bool known).Where(g => !ubisoftIdsInEpic.Contains(g.Key)));
            if (!known) ownedUnknown.Add(GameSource.Ubisoft);
        }
        if (o.Sources.Contains(GameSource.EA))
        {
            list.AddRange(EaLibrary.Scan(new EaOwned(o.StateDir), httpGet, out bool known));
            if (!known) ownedUnknown.Add(GameSource.EA);
        }
        return list;
    }

    public static string Describe(IReadOnlySet<GameSource> sources, bool oneCopy) =>
        string.Join(", ", SyncOptions.SourceOrder.Where(sources.Contains).Select(LibraryGame.LauncherLabel)
            .Concat(sources.Contains(GameSource.Emulator) ? new[] { "emulator games" } : Array.Empty<string>())) +
        (oneCopy ? " - only games you don't have on Steam, one copy of each" : " - every copy from every launcher");

    public static async Task<int> RunAsync(HeroicInstall? heroic, SteamInstall steam, SteamUser user, SyncOptions o)
    {
        var target = o.Target ?? (heroic is not null ? ShortcutTarget.DirectHeroic(heroic)
            : throw new InvalidOperationException("No shortcut target and no Heroic."));
        var urlTarget = o.UrlTarget ?? target;

        Ui.Section("Reading your game libraries");
        Ui.Info($"Syncing: {Describe(o.Sources, o.OneCopy)}");
        using var store = new SteamStore(o.StateDir, o.HttpGet);
        var library = ReadLibrary(heroic, o, store.Get, out var summary, out var ownedUnknown, out var emulators);
        foreach (var line in summary.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("[!!] ", StringComparison.Ordinal)) Ui.Warn(line[5..]);
            else if (line.StartsWith("    ", StringComparison.Ordinal)) Ui.Info(line.Trim());
            else Ui.Ok(line);
        }
        Ui.Info($"Steam account folder: {user.AccountId}");
        var libById = library.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First());
        // Emulator games aren't looked up here: their artwork is found after the plan, and they have no Store note.
        var picked = library.Where(g => o.Sources.Contains(g.Source) && !g.IsApp && g.Source != GameSource.Emulator).ToList();

        // ---- Steam ids (for "one copy", the Steam Store notes and Ubisoft/EA images)
        var steamIds = new System.Collections.Concurrent.ConcurrentDictionary<string, uint>(StringComparer.Ordinal);
        bool needIds = o.OneCopy || o.StoreNotes || (o.Artwork && picked.Any(g => !g.FromEpic));
        if (needIds && picked.Count > 0)
        {
            Ui.Section("Finding each game on the Steam Store");
            Ui.Info($"Looking up {picked.Count} games (only new ones take time; answers are remembered)...");
            await Parallel.ForEachAsync(picked, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (g, ct) =>
            {
                if (await store.ResolveAsync(g, ct) is uint id) steamIds[g.Id] = id;
            });
            store.Save();
            Ui.Ok($"{steamIds.Count} of {picked.Count} games are also sold on Steam.");
        }
        IReadOnlySet<uint>? owned = null;
        if (o.OneCopy)
        {
            var r = await SteamOwnership.LoadAsync(steam, user, o.SteamApiKey, o.HttpGet ?? store.Get, CancellationToken.None);
            owned = r.AppIds;
            Ui.Ok($"Games you own on Steam: {r.Description}.");
            if (!r.Complete)
            {
                Ui.Warn("Steam games you never installed or played on this PC are not known, so they may be added again.");
                Ui.Info("Add a Steam Web API key to check your whole Steam library (see the README).");
            }
        }

        var shortcuts = ShortcutsFile.Load(user.ShortcutsPath);
        var plan = Plan(library, shortcuts, o, target, steamIds, owned, ownedUnknown, emulators?.RomPaths);
        ShortcutTarget TargetFor(LibraryGame g) => g.ViaHeroic ? target : urlTarget;
        static string Tag(LibraryGame g) => g.Source == GameSource.Epic ? "" : $"  [{g.Platform ?? LibraryGame.LauncherLabel(g.Source)}]";

        Ui.Section("What changes in Steam");
        if (plan.ToAdd.Count > 0)
        {
            Console.WriteLine($"  New games ({plan.ToAdd.Count}):");
            foreach (var g in plan.ToAdd) Console.WriteLine($"    + {plan.NameOf(g)}{Tag(g)}{(g.IsInstalled ? "" : "  (not installed yet)")}");
        }
        if (plan.ToUpdate.Count > 0)
        {
            Console.WriteLine($"  Updated ({plan.ToUpdate.Count}):");
            foreach (var (g, e) in plan.ToUpdate)
                Console.WriteLine($"    ~ {plan.NameOf(g)}{(e.GetString("AppName") != plan.NameOf(g) ? $" (was \"{e.GetString("AppName")}\")" : "")}");
        }
        if (plan.ToRemove.Count > 0)
        {
            Console.WriteLine($"  Removed ({plan.ToRemove.Count}):");
            foreach (var (e, reason) in plan.ToRemove) Console.WriteLine($"    x {e.GetString("AppName")} ({reason})");
        }
        if (plan.Skipped.Count > 0)
        {
            Console.WriteLine($"  Not added ({plan.Skipped.Count}):");
            foreach (var (g, reason) in plan.Skipped) Console.WriteLine($"    - {g.Title}: {reason}");
        }
        // Shortcuts of the program's old name (HeroicSteamSync.exe) that the plan leaves alone.
        var self = o.UrlTarget ?? target;
        var updating = plan.ToUpdate.Select(x => x.Entry).Concat(plan.ToRemove.Select(x => x.Entry)).ToHashSet(ReferenceEqualityComparer.Instance);
        var oldProgram = self.LaunchPrefix.EndsWith("play ", StringComparison.Ordinal) && !OldName.IsTarget(self)
            ? shortcuts.Entries.Where(e => OldName.Runs(e) && !updating.Contains(e)).ToList() : new List<KvNode>();
        if (oldProgram.Count > 0) Console.WriteLine($"  Other games that now start with this program instead of {OldName.Program}.exe: {oldProgram.Count}");
        int unchanged = plan.Existing.Count - plan.ToUpdate.Count;
        Ui.Ok($"{plan.ToAdd.Count} new, {plan.ToUpdate.Count} updated, {plan.ToRemove.Count} removed, {unchanged} already up to date.");

        if (o.DryRun) { Ui.Warn("Test run (--dry-run): nothing was changed."); return 0; }

        // ---- apply shortcut changes in memory
        var gridRenames = new List<(uint From, uint To)>();
        foreach (var (g, e) in plan.ToUpdate)
        {
            uint oldId = ShortcutsFile.ShortIdOf(e);
            var t = TargetFor(g);
            ShortcutsFile.Refresh(e, plan.NameOf(g), t.Exe, t.StartDir, t.LaunchOptionsForUrl(g.LaunchUrl));
            uint newId = ShortcutsFile.ShortIdOf(e);
            if (newId == oldId) continue;
            gridRenames.Add((oldId, newId));
            MoveIconPath(user.GridDir, e, oldId, newId);
        }
        foreach (var e in oldProgram)
        {
            uint oldId = ShortcutsFile.ShortIdOf(e);
            OldName.Retarget(e, self);
            uint newId = ShortcutsFile.ShortIdOf(e);
            gridRenames.Add((oldId, newId));
            MoveIconPath(user.GridDir, e, oldId, newId);
        }
        foreach (var g in plan.ToAdd)
        {
            var t = TargetFor(g);
            shortcuts.Add(ShortcutsFile.NewEntry(plan.NameOf(g), t.Exe, t.StartDir, t.LaunchOptionsForUrl(g.LaunchUrl), icon: "", lastPlayTime: 0));
        }
        foreach (var (e, _) in plan.ToRemove) shortcuts.Remove(e);
        bool shortcutsChange = plan.ToAdd.Count > 0 || plan.ToRemove.Count > 0 || plan.ToUpdate.Count > 0 || oldProgram.Count > 0;

        var ours = shortcuts.Entries
            .Select(e => (Entry: e, Id: ManagedShortcut.IdOf(e.GetString("LaunchOptions"))))
            .Where(x => x.Id is not null)
            .Select(x => (x.Entry, Id: x.Id!, Game: libById.GetValueOrDefault(x.Id!)))
            .ToList();
        var epicIds = ours.Where(x => x.Id.StartsWith("epic:", StringComparison.Ordinal)).Select(x => ShortcutsFile.ShortIdOf(x.Entry)).Distinct().ToList();
        // Exclusions are managed only for games whose install state is known this run.
        var known = ours.Where(x => x.Game is not null && o.Sources.Contains(x.Game.Source)).ToList();
        var knownIds = known.Select(x => ShortcutsFile.ShortIdOf(x.Entry)).Distinct().ToList();
        var installedIds = known.Where(x => x.Game!.IsInstalled).Select(x => ShortcutsFile.ShortIdOf(x.Entry)).Distinct().ToList();
        var notInstalledIds = knownIds.Except(installedIds).ToList();

        // ---- collections (in memory)
        Collections? collections = null;
        bool anyHide = o.HideUninstalledInInstalled || o.HideUninstalledIn.Count > 0;
        if ((o.CollectionName is not null || anyHide || o.SteamOnlyCollection || gridRenames.Count > 0) && File.Exists(user.CollectionsPath))
        {
            collections = Collections.Parse(File.ReadAllText(user.CollectionsPath), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (collections is null) Ui.Warn("Steam's collections file has an unexpected format, so collections are left alone.");
        }
        if (collections is not null)
        {
            collections.RenameGames(gridRenames.GroupBy(r => r.From).ToDictionary(r => r.Key, r => r.First().To)); // also in Favorites, Hidden and your own
            if (o.CollectionName is { } name)
            {
                // No empty collection is created: Epic may not be picked, or its games were removed from the menu.
                if (epicIds.Count > 0) collections.SetOwnCollection(name, epicIds); else collections.DeleteOwnCollection(name);
                foreach (var (source, title) in new[] { (GameSource.Ubisoft, SyncOptions.UbisoftCollectionName), (GameSource.EA, SyncOptions.EaCollectionName),
                             (GameSource.Gog, SyncOptions.GogCollectionName),
                             (GameSource.Emulator, SyncOptions.EmulatorCollectionName) })
                    if (o.Sources.Contains(source))
                        collections.FillCollection(title, ours.Where(x => x.Id.StartsWith(LibraryGame.SourceKey(source) + ":", StringComparison.Ordinal)).Select(x => x.Entry)
                            .Concat(plan.Present.Where(x => x.Game.Source == source && !x.Game.FromEpic).Select(x => x.Entry))
                            .Select(ShortcutsFile.ShortIdOf));
                // 0.2-0.4 also made these two; they are no longer wanted.
                collections.DeleteOwnCollection($"{name} - Installed");
                collections.DeleteOwnCollection($"{name} - Not installed");
            }
            if (o.HideUninstalledInInstalled)
            {
                int n = collections.SetExclusions(SyncOptions.InstalledCollectionName, notInstalledIds, knownIds, dynamicOnly: true);
                if (n > 0)
                    Ui.Ok($"\"{SyncOptions.InstalledCollectionName}\" collection: {installedIds.Count} installed games in, {notInstalledIds.Count} not-installed kept out.");
                else
                {
                    Ui.Info($"Tip: create a dynamic collection named \"{SyncOptions.InstalledCollectionName}\" in Steam (Collections > New dynamic collection,");
                    Ui.Info("filter Installed) and sync again: it will show only the games you really have installed.");
                }
            }
            if (o.SteamOnlyCollection)
                collections.SetOwnDynamicCollection(SyncOptions.SteamOnlyCollectionName, shortcuts.Entries.Select(ShortcutsFile.ShortIdOf));
            foreach (var hideIn in o.HideUninstalledIn)
                if (collections.SetExclusions(hideIn, notInstalledIds, knownIds) == 0)
                    Ui.Warn($"No collection named \"{hideIn}\". Your collections: {string.Join(", ", collections.Names())}");
        }
        bool collectionChange = collections?.Changed == true;

        // ---- images and icons: grid files, which Steam doesn't overwrite, so they are written while Steam is open
        if (emulators is not null) emulators.Emulators.Save(o.StateDir); // for Play: which emulator runs each system
        var emulatorArt = new Dictionary<string, GameArt>(StringComparer.Ordinal);
        var emulatorGames = known.Where(x => x.Game!.Source == GameSource.Emulator).Select(x => x.Game!).ToList();
        if (o.Artwork && emulatorGames.Count > 0) await FindEmulatorArtAsync(emulatorGames, o, store, steamIds, emulatorArt);

        Ui.Section("Updating Steam");
        var artState = ArtworkState.Load(o.StateDir, user.AccountId);
        if (gridRenames.Count > 0)
        {
            Ui.Ok($"Images of {MoveGridImages(user.GridDir, gridRenames)} renamed games moved along with them.");
            artState.Rename(gridRenames);
        }
        if (o.Artwork)
        {
            var jobs = new List<(uint Id, string? Portrait, string? Wide, string? Logo, string? Hero, string? OtherPortrait, string? OtherWide, string? OtherHero)>();
            foreach (var x in known)
            {
                var g = x.Game!;
                uint id = ShortcutsFile.ShortIdOf(x.Entry);
                if (g.FromEpic) jobs.Add((id, g.ArtPortrait, g.ArtWide, g.ArtLogo, null, null, null, null));
                else if (emulatorArt.TryGetValue(g.Id, out var a)) jobs.Add((id, a.Portrait, a.Wide, a.Logo, a.Hero, null, null, null)); // SteamGridDB
                else if (steamIds.TryGetValue(g.Id, out var sid)) // Ubisoft Connect, EA app, GOG and emulator games sold on Steam: Steam's images
                {
                    var img = SteamStore.LibraryImages(sid);
                    jobs.Add((id, img.Portrait, img.Wide, img.Logo, img.Hero, g.ArtPortrait, g.ArtWide, g.ArtHero));
                }
                else if (g.ArtPortrait is not null || g.ArtWide is not null) // not on Steam: the launcher's own images
                    jobs.Add((id, g.ArtPortrait, g.ArtWide, g.ArtLogo, g.ArtHero, null, null, null));
            }
            using var art = new Artwork(user.GridDir, artState, o.RedownloadImages);
            var results = new ArtworkResult();
            await Parallel.ForEachAsync(jobs, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (j, ct) =>
            {
                var r = await art.RefreshAsync(j.Id, j.Portrait, j.Wide, j.Logo, ct, j.Hero, j.OtherPortrait, j.OtherWide, j.OtherHero);
                lock (results) results.Add(r);
            });
            var imgLine = $"Images: {results.Written} downloaded, {results.Unchanged} already up to date" +
                          (results.KeptCustom > 0 ? $", {results.KeptCustom} kept because you changed them in Steam" : "") + ".";
            Ui.Ok(imgLine);
            if (results.Failed > 0) Ui.Warn($"{results.Failed} images could not be downloaded; the next sync tries again.");

            var ownIcons = emulatorArt.Where(a => a.Value.Icon is not null).ToDictionary(a => a.Key, a => new[] { a.Value.Icon! }, StringComparer.Ordinal);
            if (o.Icons && await SetIconsAsync(user, known, steamIds, ownIcons, store, art)) shortcutsChange = true;
            artState.Save();
        }

        // ---- Steam Store notes: worked out now, written while Steam is closed
        var notes = o.StoreNotes ? PlanStoreNotes(user, known.Where(x => x.Game!.Source != GameSource.Emulator).Select(x => (x.Entry, x.Game!)).ToList(), steamIds) : null;
        bool notesChange = notes is { Writes.Count: > 0 } || notes is { Deletes.Count: > 0 };

        // ---- Steam must be closed while we write its files
        bool steamWasRunning = o.SteamRunning();
        if (steamWasRunning && (shortcutsChange || collectionChange || notesChange))
        {
            if (!o.RestartSteam)
            {
                Ui.Error("Steam is open. Close Steam and run the sync again (or run it without --no-restart-steam).");
                return 2;
            }
            Ui.Info("Closing Steam while its files are updated. It starts again by itself at the end...");
            if (!steam.Shutdown(TimeSpan.FromSeconds(60)))
            {
                Ui.Error("Steam did not close within a minute, so nothing was changed. Close Steam yourself and run the sync again.");
                return 3;
            }
        }

        // From here on Steam may have been closed by us: start it again even if a step below fails.
        try
        {
            var backupDir = Path.Combine(o.BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            if (shortcutsChange)
            {
                Backup(user.ShortcutsPath, backupDir);
                WriteAtomic(user.ShortcutsPath, shortcuts.Serialize());
                Ui.Ok("Games saved to Steam.");
                Ui.Info($"Backup of the previous list: {backupDir}");
            }

            if (collectionChange)
            {
                Backup(user.CollectionsPath, backupDir);
                WriteAtomic(user.CollectionsPath, System.Text.Encoding.UTF8.GetBytes(collections!.ToJson()));
                Ui.Ok("Collections updated.");
            }

            if (notes is not null)
            {
                foreach (var path in notes.Deletes) File.Delete(path);
                foreach (var (path, json) in notes.Writes) WriteAtomic(path, System.Text.Encoding.UTF8.GetBytes(json));
                Ui.Ok(notes.Summary);
            }
        }
        finally
        {
            if (steamWasRunning && o.RestartSteam)
            {
                Ui.Info("Starting Steam again...");
                try { steam.Start(); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    Ui.Warn($"Could not start Steam again ({ex.Message}). Please start it yourself.");
                }
            }
        }
        Console.WriteLine();
        Ui.Ok("All done. Your games are in Steam.");
        return 0;
    }

    internal sealed record NotesPlan(List<(string Path, string Json)> Writes, List<string> Deletes, string Summary);

    /// <summary>
    /// A "Steam Store" note for every synced game: the link to its Steam Store page when the game is sold on Steam,
    /// otherwise a link to the Steam Store search for its title (replaced by the page link once it's found).
    /// Notes files from versions up to 0.7.1 whose name Steam doesn't read (names with ™, é, ...) are deleted when
    /// they hold only the tool's note.
    /// </summary>
    internal static NotesPlan PlanStoreNotes(SteamUser user, List<(KvNode Entry, LibraryGame Game)> synced, IReadOnlyDictionary<string, uint> steamIds)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var writes = new List<(string, string)>();
        var deletes = new List<string>();
        int upToDate = 0, skipped = 0, searchLinks = 0;
        foreach (var (entry, game) in synced.OrderBy(x => x.Entry.GetString("AppName"), StringComparer.OrdinalIgnoreCase))
        {
            string content;
            if (steamIds.TryGetValue(game.Id, out var appId)) content = SteamNotes.Content(appId);
            else { content = SteamNotes.SearchContent(game.Title); searchLinks++; }
            var name = entry.GetString("AppName");
            var path = Path.Combine(user.NotesDir, SteamNotes.FileName(name));
            string? existing = File.Exists(path) ? File.ReadAllText(path) : null;
            switch (SteamNotes.Apply(existing, content, now, out var json, name))
            {
                case SteamNotes.Result.Write: writes.Add((path, json!)); break;
                case SteamNotes.Result.UpToDate: upToDate++; break;
                default: skipped++; Ui.Warn($"The notes file of \"{name}\" has an unknown format, so it was left alone."); break;
            }
            var oldPath = Path.Combine(user.NotesDir, SteamNotes.OldFileName(name));
            if (!string.Equals(oldPath, path, StringComparison.Ordinal) && File.Exists(oldPath) && SteamNotes.OnlyOurNote(File.ReadAllText(oldPath)))
                deletes.Add(oldPath);
        }
        var summary = $"Steam Store links (in each game's Notes): {writes.Count} written, {upToDate} already up to date" +
                      (searchLinks > 0 ? $"; {searchLinks} games not found on Steam link to a Store search instead" : "") +
                      (deletes.Count > 0 ? $"; {deletes.Count} old notes files with a wrong name removed" : "") +
                      (skipped > 0 ? $"; {skipped} skipped (notes file in an unknown format)." : ".");
        return new NotesPlan(writes, deletes, summary);
    }

    /// <summary>
    /// Gives every synced game found on Steam the icon Steam shows for it in the library list: downloaded to
    /// grid\&lt;id&gt;_icon.jpg and set as the shortcut's icon. GOG games use GOG's own square icon when Steam has none
    /// (or doesn't sell the game). An icon you chose yourself (any other path) is kept. True when a shortcut changed.
    /// </summary>
    private static async Task<bool> SetIconsAsync(SteamUser user, List<(KvNode Entry, string Id, LibraryGame? Game)> known,
        IReadOnlyDictionary<string, uint> steamIds, IReadOnlyDictionary<string, string[]> ownIcons, SteamStore store, Artwork art)
    {
        var wanted = known.Where(x => (ownIcons.ContainsKey(x.Game!.Id) || steamIds.ContainsKey(x.Game!.Id) || x.Game.ArtIcon is not null)
            && IsOurIcon(user.GridDir, x.Entry)).ToList();
        if (wanted.Count == 0) return false;
        var urls = await store.IconUrlsAsync(wanted.Where(x => !ownIcons.ContainsKey(x.Game!.Id) && steamIds.ContainsKey(x.Game!.Id))
            .Select(x => steamIds[x.Game!.Id]), CancellationToken.None);
        int set = 0, failed = 0;
        bool changed = false;
        await Parallel.ForEachAsync(wanted, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (x, ct) =>
        {
            var candidates = ownIcons.TryGetValue(x.Game!.Id, out var own) ? own : IconCandidates(x.Game!, steamIds, urls);
            if (candidates.Length == 0) return;
            var (outcome, path) = await art.RefreshIconAsync(ShortcutsFile.ShortIdOf(x.Entry), candidates, ct);
            lock (urls)
            {
                if (outcome == ArtworkOutcome.Failed) failed++;
                if (path is not null && ShortcutsFile.SetIcon(x.Entry, path)) { changed = true; set++; }
            }
        });
        Ui.Ok($"Icons: {set} set, {wanted.Count - set - failed} already set or without an icon.");
        if (failed > 0) Ui.Warn($"{failed} icons could not be downloaded; the next sync tries again.");
        return changed;
    }

    /// <summary>
    /// Artwork for emulator games: SteamGridDB's covers, banners, logos and icons with a key; for games it doesn't have
    /// (or without a key), Steam's own images when a game of the same title is sold on Steam.
    /// </summary>
    private static async Task FindEmulatorArtAsync(List<LibraryGame> games, SyncOptions o, SteamStore store,
        System.Collections.Concurrent.ConcurrentDictionary<string, uint> steamIds, Dictionary<string, GameArt> found)
    {
        Ui.Section("Finding artwork for your emulator games");
        var results = new System.Collections.Concurrent.ConcurrentDictionary<string, GameArt>(StringComparer.Ordinal);
        if (o.SteamGridDbKey is { Length: > 0 } key)
        {
            Ui.Info($"Looking up {games.Count} games on SteamGridDB (only new ones take time; answers are remembered)...");
            using var sgdb = new SteamGridDb(key, o.StateDir, o.RedownloadImages, o.SteamGridDbHandler);
            await Parallel.ForEachAsync(games, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (g, ct) =>
            {
                if (await sgdb.FindAsync(g.Title, ct) is { } art) results[g.Id] = art;
            });
            sgdb.Save();
            if (sgdb.KeyRejected) Ui.Warn("SteamGridDB refused your API key. Check it at https://www.steamgriddb.com/profile/preferences/api " +
                                          "and run the sync with --steamgriddb-key <key>.");
            else if (sgdb.RateLimited) Ui.Warn("SteamGridDB asked the tool to slow down; the next sync finds the rest.");
            Ui.Ok($"SteamGridDB: artwork for {results.Count} of {games.Count} games.");
        }
        var rest = games.Where(g => !results.ContainsKey(g.Id)).ToList();
        if (rest.Count > 0)
        {
            await Parallel.ForEachAsync(rest, new ParallelOptions { MaxDegreeOfParallelism = 6 }, async (g, ct) =>
            {
                if (await store.ResolveAsync(g, ct) is uint id) steamIds[g.Id] = id;
            });
            store.Save();
            int onSteam = rest.Count(g => steamIds.ContainsKey(g.Id));
            if (onSteam > 0) Ui.Ok($"{onSteam} {(onSteam == 1 ? "game is" : "games are")} also sold on Steam and get Steam's images.");
            if (o.SteamGridDbKey is null)
            {
                Ui.Info("Tip: with a free SteamGridDB API key your emulator games get covers, banners, logos and icons.");
                Ui.Info("Get one at https://www.steamgriddb.com/profile/preferences/api, then run the sync with --steamgriddb-key <key>.");
            }
        }
        foreach (var (id, art) in results) found[id] = art;
    }

    /// <summary>Where a game's icon comes from: Steam's icon of its Steam version, then the launcher's own icon (GOG).</summary>
    internal static string[] IconCandidates(LibraryGame g, IReadOnlyDictionary<string, uint> steamIds, IReadOnlyDictionary<uint, string[]> steamIcons) =>
        (steamIds.TryGetValue(g.Id, out var sid) && steamIcons.TryGetValue(sid, out var fromSteam) ? fromSteam : Array.Empty<string>())
        .Concat(g.ArtIcon is { } own ? new[] { own } : Array.Empty<string>()).ToArray();

    /// <summary>The shortcut has no icon, or one the tool set (grid\&lt;id&gt;_icon.*).</summary>
    internal static bool IsOurIcon(string gridDir, KvNode entry)
    {
        var icon = entry.GetString("icon");
        if (icon.Length == 0) return true;
        return string.Equals(Path.GetDirectoryName(icon), gridDir, StringComparison.OrdinalIgnoreCase) &&
               Path.GetFileNameWithoutExtension(icon).EndsWith("_icon", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The shortcut's icon, when it is the tool's own grid file (named after the id), follows a changed id too.</summary>
    private static void MoveIconPath(string gridDir, KvNode entry, uint from, uint to)
    {
        var icon = entry.GetString("icon");
        if (icon.Length > 0 && IsOurIcon(gridDir, entry) && Path.GetFileNameWithoutExtension(icon) == $"{from}_icon")
            ShortcutsFile.SetIcon(entry, Path.Combine(gridDir, $"{to}_icon{Path.GetExtension(icon)}"));
    }

    /// <summary>Renames grid images when a shortcut's id changed, so its artwork follows it. Never overwrites.</summary>
    internal static int MoveGridImages(string gridDir, IEnumerable<(uint From, uint To)> renames)
    {
        if (!Directory.Exists(gridDir)) return 0;
        int moved = 0;
        foreach (var (from, to) in renames)
        {
            bool any = false;
            foreach (var suffix in new[] { "p", "", "_hero", "_logo", "_icon" })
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

    internal static void Backup(string path, string backupDir)
    {
        if (!File.Exists(path)) return;
        Directory.CreateDirectory(backupDir);
        File.Copy(path, Path.Combine(backupDir, Path.GetFileName(path)), overwrite: true);
    }

    internal static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".heroicsync.tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }
}
