using SteamLibraryHub;
using SteamLibraryHub.Emulation;
using SteamLibraryHub.Heroic;
using SteamLibraryHub.Library;
using SteamLibraryHub.Steam;

string Usage = $"""
Steam Library Hub {AppInfo.Version} - your games from Epic and GOG (via Heroic), Ubisoft Connect, the EA app and emulators in Steam.

Usage:
  SteamLibraryHub [sync] [options]   Add your games to Steam / update them (default command)
  SteamLibraryHub list   [options]   Show the games found in each launcher
  SteamLibraryHub remove <list>      Remove only these launchers' games from Steam, and leave them out of the
                                     next syncs: epic, gog, ubisoft, ea or emulators, comma separated
  SteamLibraryHub restore [options]  Remove everything this tool added to Steam and this PC (its games,
                                     collections, images, notes and files), and restore Steam as it was
  SteamLibraryHub play <link>        What the Steam shortcuts run: heroic:// (installs the Epic game if
                                     needed, or has Heroic install the GOG game, then starts it),
                                     uplay://, origin2:// or emulator:// links

When started by hand, a menu first asks what to do: sync, remove one launcher's games, or undo everything.
The sync then asks which launchers to sync, whether to skip games you already have on Steam and whether to add
emulator games. Pressing Enter keeps your last answer. These options answer instead:
  --sources <list>              epic, gog, ubisoft, ea or all, comma separated (menu choices 3, 4, 1, 2, 5);
                                add emulators to also add emulator games
  --one-copy                    Only games you don't have on Steam, one copy of each game
  --all-copies                  Every copy from every launcher
  --steam-api-key <key>         Check your whole Steam library (https://steamcommunity.com/dev/apikey);
                                saved for next time. Without it: the Steam games installed or played on this PC
  --no-menu                     Don't ask; use the last answers (default: all launchers, all copies)

Emulator games (each game in Steam starts its emulator; they go in the "Emulator" collection):
  --roms <folder>               Add the games in this folder of ROMs (can be repeated); saved
  --no-emulators                Don't add emulator games (the ones already in Steam stay)
  --emulators-folder <folder>   Also look for emulators in this folder (can be repeated); saved
  --steamgriddb-key <key>       Covers, banners, logos and icons from SteamGridDB
                                (https://www.steamgriddb.com/profile/preferences/api); saved. "" removes it

Sync options:
  --dry-run                     Show what would change; write nothing
  --no-restart-steam            If Steam is open, stop instead of closing and restarting it
  --hide-uninstalled-in <name>  Also keep not-installed games out of this collection of yours
                                (can be repeated). Your dynamic "Installed" collection is always handled.
  --keep-uninstalled-in-installed  Don't touch your "Installed" collection
  --collection <name>           Name of the collection with all Epic games (default "Epic Games")
  --no-collection               Don't create or update any collection (Epic Games, GOG, Ubisoft, EA, Emulator)
  --no-store-notes              Don't add the "Steam Store" link note to the games
  --no-steam-collection         Don't create or update the "Steam" collection (only your Steam games)
  --no-icons                    Don't set the games' Steam icons
  --no-pause                    Don't wait for Enter at the end when started by double-click
  --include-apps                Also add apps from your Epic library (Discord, ...); left out by default
  --prune                       Remove shortcuts of games no longer in your libraries
  --no-art                      Don't download library images
  --redownload-images           Download all images again (images you changed in Steam are still kept)
  --direct-heroic               Point Epic and GOG shortcuts straight at Heroic (no install from Steam)
  --user <accountId>            Steam user (folder name under Steam\userdata)
  --steam-path <dir>            Steam folder (default: from the registry)
  --heroic-exe <file>           Heroic.exe (default: found automatically)
  --heroic-data <dir>           Heroic data folder (default: %APPDATA%\heroic)

Remove and restore options (also --dry-run, --no-restart-steam, --user, --steam-path):
  --yes                         Don't ask before removing (needed when nobody can answer, e.g. a script)
  --no-backup                   Don't keep a zip of what is removed (by default it goes to Documents,
                                or for remove to %LOCALAPPDATA%\SteamLibraryHub\backups)
  Without --user, they change every Steam account on this PC.

Shortcuts point at this program, so keep it in a fixed folder and run the sync again if you move it.
""";

var argsList = args.ToList();
string command = argsList.Count > 0 && !argsList[0].StartsWith("-") ? argsList[0] : "sync";
if (argsList.Count > 0 && argsList[0] == command) argsList.RemoveAt(0);

bool Flag(string name) => argsList.Remove(name);
string? Value(string name)
{
    int i = argsList.IndexOf(name);
    if (i < 0) return null;
    if (i + 1 >= argsList.Count) throw new ArgumentException($"{name} needs a value");
    var v = argsList[i + 1];
    argsList.RemoveRange(i, 2);
    return v;
}

bool noPause = argsList.Remove("--no-pause");
var log = command == "sync" ? ConsoleLog.Start() : null;
int exitCode = await RunAsync();
if (command is "sync" or "list" or "remove" or "restore" && !noPause && ConsoleLog.StartedByDoubleClick())
{
    Console.WriteLine(log is null ? "\nPress Enter to close." : $"\nLog saved to {log.Path}. Press Enter to close.");
    Console.ReadLine();
}
log?.Dispose();
return exitCode;

async Task<int> RunAsync()
{
try
{
    if (command is "help" or "-h" or "--help" || Flag("--help") || Flag("-h")) { Console.WriteLine(Usage); return 0; }

    bool dryRun = Flag("--dry-run");
    Flag("--restart-steam"); // still accepted: restarting Steam is now the default
    Flag("--include-third-party"); // still accepted: Epic games run by Ubisoft Connect / the EA app follow menu choices 1 and 2
    bool noRestart = Flag("--no-restart-steam");
    bool noNotes = Flag("--no-store-notes");
    bool noSteamCollection = Flag("--no-steam-collection");
    bool noIcons = Flag("--no-icons");
    bool includeApps = Flag("--include-apps");
    bool prune = Flag("--prune");
    bool noArt = Flag("--no-art");
    bool redownload = Flag("--redownload-images");
    bool noCollection = Flag("--no-collection");
    bool directHeroic = Flag("--direct-heroic");
    string? collection = Value("--collection");
    bool keepInInstalled = Flag("--keep-uninstalled-in-installed");
    var hideIn = new List<string>();
    for (string? h; (h = Value("--hide-uninstalled-in")) is not null;) hideIn.Add(h);
    string? sourcesArg = Value("--sources");
    bool oneCopyFlag = Flag("--one-copy");
    bool allCopiesFlag = Flag("--all-copies");
    string? apiKeyArg = Value("--steam-api-key");
    bool noMenu = Flag("--no-menu");
    var romsArg = new List<string>();
    for (string? r; (r = Value("--roms")) is not null;) romsArg.Add(Path.TrimEndingDirectorySeparator(r.Trim().Trim('"')));
    var emulatorFoldersArg = new List<string>();
    for (string? f; (f = Value("--emulators-folder")) is not null;) emulatorFoldersArg.Add(Path.TrimEndingDirectorySeparator(f.Trim().Trim('"')));
    bool noEmulators = Flag("--no-emulators");
    string? sgdbKeyArg = Value("--steamgriddb-key");
    string? user = Value("--user");
    string? steamPath = Value("--steam-path");
    string? heroicExe = Value("--heroic-exe");
    string? heroicData = Value("--heroic-data");
    bool yes = Flag("--yes");
    bool noBackup = Flag("--no-backup");

    // The restore deletes the tool's folder, the sync log included: no log for it.
    int RunRestore(bool interactive)
    {
        log?.Dispose();
        log = null;
        var steam = SteamInstall.Locate(steamPath);
        var users = user is null ? steam.Users() : new List<SteamUser> { steam.SelectUser(user) };
        var options = new RestoreOptions { OldStateDir = OldName.DefaultStateDir(), DryRun = dryRun, Yes = yes, RestartSteam = !noRestart, Backup = !noBackup };
        return Restore.Run(steam, users, options, interactive ? Console.In : null);
    }

    // Takes the games of some launchers out of Steam (null: asks which) and turns those launchers off. Null: went back.
    int? RunRemove(HashSet<GameSource>? sources, bool interactive)
    {
        var steam = SteamInstall.Locate(steamPath);
        var users = user is null ? steam.Users() : new List<SteamUser> { steam.SelectUser(user) };
        RestoreOptions Options(HashSet<GameSource>? s, IReadOnlyDictionary<string, GameSource> runBy) => new()
        {
            Sources = s, EpicRunBy = runBy, OldStateDir = OldName.DefaultStateDir(), BackupDir = SyncOptions.DefaultBackupRoot(),
            DryRun = dryRun, Yes = yes, RestartSteam = !noRestart, Backup = !noBackup,
        };
        var epicRunBy = Restore.EpicGamesRunElsewhere(TryHeroic(required: false));
        sources ??= Menu.AskRemove(Restore.CountGames(users, Options(null, epicRunBy)), Console.In, Console.Out);
        return sources is null ? null : Restore.Run(steam, users, Options(sources, epicRunBy), interactive ? Console.In : null);
    }

    HeroicInstall? TryHeroic(bool required)
    {
        try { return HeroicInstall.Locate(heroicExe, heroicData); }
        catch (FileNotFoundException) when (!required) { return null; }
    }

    if (command == "play")
    {
        var link = argsList.FirstOrDefault(a => a.Contains("://", StringComparison.Ordinal));
        if (link is null) { Console.Error.WriteLine("play needs a heroic://, uplay://, origin2:// or emulator:// link."); return 1; }
        if (link.StartsWith("heroic://", StringComparison.Ordinal)) return Launcher.Play(TryHeroic(required: true)!, link);
        if (link.StartsWith(EmulatorLink.Scheme, StringComparison.OrdinalIgnoreCase)) return Launcher.PlayEmulator(link);
        return Launcher.PlayUrl(link);
    }

    HashSet<GameSource>? toRemove = null;
    if (command == "remove")
    {
        var names = string.Join(",", sourcesArg is null ? argsList : argsList.Append(sourcesArg));
        argsList.Clear();
        toRemove = names.Length == 0 ? null : Menu.ParseSourceList(names)
            ?? throw new ArgumentException($"remove takes epic, gog, ubisoft, ea, all or emulators, comma separated (not \"{names}\").");
        if (toRemove is null && Console.IsInputRedirected)
            throw new ArgumentException("Say which launchers' games to remove, for example: SteamLibraryHub remove ea");
    }

    if (argsList.Count > 0) { Console.Error.WriteLine($"Unknown argument(s): {string.Join(" ", argsList)}\n\n{Usage}"); return 1; }

    if (command == "restore") return RunRestore(interactive: !Console.IsInputRedirected);

    // The first run after the program was renamed: keep the settings and records of the old one.
    try
    {
        if (command is "sync" or "list" or "remove" && OldName.CopyState(OldName.DefaultStateDir(), SyncOptions.DefaultStateDir()))
        {
            Ui.Ok($"This program used to be called {OldName.Program}. Your settings were carried over.");
            Ui.Info($"After your next sync, Steam starts your games with this program and {OldName.Program}.exe can be deleted.");
        }
    }
    catch (IOException ex)
    {
        Ui.Error($"The settings in {OldName.DefaultStateDir()} could not be carried over ({ex.Message}). Nothing was changed: please try again.");
        return 1;
    }

    if (command == "list")
    {
        var heroicForList = TryHeroic(required: false);
        var saved = Settings.Load(SyncOptions.DefaultStateDir());
        var listRoms = romsArg.Count > 0 ? romsArg : saved.RomFolders;
        var listOptions = listRoms.Count == 0 ? new SyncOptions() : new SyncOptions
        {
            Sources = new HashSet<GameSource>(SyncOptions.AllSources) { GameSource.Emulator },
            RomFolders = listRoms,
            EmulatorFolders = saved.EmulatorFolders.Concat(emulatorFoldersArg).ToList(),
        };
        using var web = new SteamStore(listOptions.StateDir);
        var all = Sync.ReadLibrary(heroicForList, listOptions, web.Get, out var summary, out _);
        foreach (var g in all.OrderBy(g => g.Source).ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase))
        {
            string state = g.IsInstalled ? "[installed]" : "[ owned   ]";
            string extra = g.IsApp ? "  (app, not synced)" : g.FromEpic && g.Source != GameSource.Epic ? $"  (Epic, runs in {LibraryGame.LauncherLabel(g.Source)})"
                : g.Platform is { } platform ? $"  [{platform}]" : "";
            Console.WriteLine($"{state} {LibraryGame.LauncherLabel(g.Source),-15} {g.Title}  ({g.Key}){extra}");
        }
        if (heroicForList is null) Console.WriteLine("Heroic isn't installed, so no Epic or GOG games are listed.");
        Console.WriteLine(summary);
        return 0;
    }
    if (command == "remove") return RunRemove(toRemove, interactive: !Console.IsInputRedirected) ?? 0;
    if (command != "sync") { Console.Error.WriteLine($"Unknown command '{command}'.\n\n{Usage}"); return 1; }

    // ---- the start menu: sync, remove one launcher's games, or undo everything
    bool interactive = !noMenu && !Console.IsInputRedirected;
    for (bool ask = interactive && sourcesArg is null; ask;)
        switch (Menu.AskStart(Console.In, Console.Out))
        {
            case StartChoice.Exit: noPause = true; return 0;
            case StartChoice.RestoreAll: return RunRestore(interactive: true);
            case StartChoice.RemoveLauncher:
                if (RunRemove(null, interactive: true) is { } done) return done;
                break; // went back: ask again
            default: ask = false; break;
        }

    // ---- the menu: which launchers, and one copy or every copy
    string stateDir = SyncOptions.DefaultStateDir();
    var settings = Settings.Load(stateDir);
    HashSet<GameSource> sources;
    var launchersBefore = settings.Sources.Where(x => x != GameSource.Emulator).ToHashSet();
    if (sourcesArg is not null)
        sources = Menu.ParseSourceList(sourcesArg) ?? throw new ArgumentException("--sources takes epic, gog, ubisoft, ea, all or emulators, comma separated.");
    else sources = interactive ? Menu.AskSources(launchersBefore, Console.In, Console.Out) : launchersBefore;
    bool emulatorsAsked = sources.Remove(GameSource.Emulator);
    if (sources.Count == 0) sources = launchersBefore; // "--sources emulators": the launchers stay as they were
    bool oneCopy = oneCopyFlag ? true
        : allCopiesFlag ? false
        : interactive && sources.Count > 0 ? Menu.AskOneCopy(settings.OneCopy, Console.In, Console.Out) : settings.OneCopy;
    if (apiKeyArg is not null) settings.SteamApiKey = string.IsNullOrWhiteSpace(apiKeyArg) ? null : apiKeyArg.Trim();
    if (oneCopy && sources.Count > 0 && settings.SteamApiKey is null && interactive && !settings.SteamApiKeyDeclined)
    {
        var key = Menu.AskSteamApiKey(Console.In, Console.Out);
        if (key is null) settings.SteamApiKeyDeclined = true; else settings.SteamApiKey = key;
    }

    // ---- emulator games: on or off, and the ROM folders
    bool emulatorsOn;
    var romFolders = settings.RomFolders;
    if (romsArg.Count > 0) { emulatorsOn = true; romFolders = romsArg; }
    else if (noEmulators) emulatorsOn = false;
    else if (emulatorsAsked) emulatorsOn = true;
    else if (interactive)
        (emulatorsOn, romFolders) = Menu.AskEmulators(settings.Sources.Contains(GameSource.Emulator), settings.RomFolders, Console.In, Console.Out, FolderPicker.Pick);
    else emulatorsOn = settings.Sources.Contains(GameSource.Emulator);
    if (emulatorsOn && romFolders.Count == 0)
    {
        Ui.Warn("Emulator games: no ROM folder chosen yet, so they are skipped. Run the sync with --roms <folder>.");
        emulatorsOn = false;
    }
    settings.RomFolders = romFolders;
    foreach (var f in emulatorFoldersArg.Where(f => !settings.EmulatorFolders.Contains(f, StringComparer.OrdinalIgnoreCase)))
        settings.EmulatorFolders.Add(f);
    if (sgdbKeyArg is not null) settings.SteamGridDbKey = string.IsNullOrWhiteSpace(sgdbKeyArg) ? null : sgdbKeyArg.Trim();
    if (emulatorsOn && !noArt && settings.SteamGridDbKey is null && interactive && !settings.SteamGridDbKeyDeclined)
    {
        var key = Menu.AskSteamGridDbKey(Console.In, Console.Out);
        if (key is null) settings.SteamGridDbKeyDeclined = true; else settings.SteamGridDbKey = key;
    }

    settings.Sources = emulatorsOn ? new HashSet<GameSource>(sources) { GameSource.Emulator } : sources;
    settings.OneCopy = oneCopy;
    if (!dryRun) settings.Save(stateDir);

    if (sources.Count == 0 && !emulatorsOn)
    {
        Ui.Warn("Nothing to sync: no launcher is picked. Run the sync by hand and pick one, or use --sources.");
        return 0;
    }

    // ---- are the picked launchers installed and signed in? Offers to install / open them when started by hand.
    sources = Setup.Ensure(sources, s => Setup.Check(s, heroicExe, heroicData, stateDir), Setup.InstallWithWinget,
        s => Setup.Open(s, heroicExe, heroicData), interactive ? Console.In : null, Console.Out);
    EmulatorLibrary? emulatorGames = null;
    if (emulatorsOn)
    {
        sources.Add(GameSource.Emulator);
        if (interactive) emulatorGames = FindEmulatorGames(settings, stateDir, dryRun);
    }
    if (sources.Count == 0)
    {
        Ui.Error("Nothing to sync: none of the launchers you picked is ready. Set one up and run the sync again.");
        return 1;
    }

    var heroic = TryHeroic(required: directHeroic);
    var self = ShortcutTarget.Self();
    var target = directHeroic ? ShortcutTarget.DirectHeroic(heroic!) : self;
    WarnIfTemporaryLocation();

    var steam = SteamInstall.Locate(steamPath);
    var steamUser = steam.SelectUser(user);
    var options = new SyncOptions
    {
        DryRun = dryRun,
        RestartSteam = !noRestart,
        StoreNotes = !noNotes,
        SteamOnlyCollection = !noSteamCollection,
        Icons = !noIcons,
        Sources = sources,
        OneCopy = oneCopy,
        SteamApiKey = settings.SteamApiKey,
        IncludeApps = includeApps,
        Prune = prune,
        Artwork = !noArt,
        RedownloadImages = redownload,
        CollectionName = noCollection ? null : (collection ?? "Epic Games"),
        HideUninstalledInInstalled = !keepInInstalled,
        HideUninstalledIn = hideIn.Where(h => !h.Equals(SyncOptions.InstalledCollectionName, StringComparison.OrdinalIgnoreCase) || keepInInstalled).ToList(),
        Target = target,
        UrlTarget = self,
        StateDir = stateDir,
        RomFolders = settings.RomFolders,
        EmulatorFolders = settings.EmulatorFolders,
        SteamGridDbKey = settings.SteamGridDbKey,
        Emulators = emulatorGames,
    };
    return await Sync.RunAsync(heroic, steam, steamUser, options);
}
catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or InvalidOperationException
                              or InvalidDataException or ArgumentException or UnauthorizedAccessException)
{
    Ui.Error(ex.Message);
    if (command == "play") { Console.Error.WriteLine("\nPress Enter to close."); Console.ReadLine(); }
    return 1;
}

}

// Started by hand: scans the ROM folders now, and when a system's games have no emulator, offers to pick the folder
// where it is (remembered for next time).
static EmulatorLibrary FindEmulatorGames(Settings settings, string stateDir, bool dryRun)
{
    var scan = RomScanner.Scan(settings.RomFolders);
    var games = EmulatorLibrary.From(settings.RomFolders, scan, EmulatorFinder.Find(settings.EmulatorFolders, settings.RomFolders));
    if (games.WithoutEmulator.Count == 0) return games;
    Ui.Section("Emulators");
    foreach (var (system, count) in games.WithoutEmulator)
        Ui.Warn($"{system.Name}: {count} {(count == 1 ? "game" : "games")}, but no emulator for it was found. {games.Emulators.Advice(system)}.");
    if (!Ui.AskYesNo(Console.In, Console.Out, "Is it on this PC, in a folder the tool didn't look in? Choose that folder now", false)) return games;
    var folder = Menu.ChooseFolder("Choose the folder of your emulator (or a folder with several emulators in it).", "the emulator's folder",
        settings.EmulatorFolders.LastOrDefault() ?? "", Console.In, Console.Out, FolderPicker.Pick);
    if (folder is null) return games;
    if (!settings.EmulatorFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) settings.EmulatorFolders.Add(folder);
    if (!dryRun) settings.Save(stateDir);
    games = EmulatorLibrary.From(settings.RomFolders, scan, EmulatorFinder.Find(settings.EmulatorFolders, settings.RomFolders));
    foreach (var (system, _) in games.WithoutEmulator) Ui.Warn($"Still no emulator for {system.Name} found there.");
    return games;
}

static void WarnIfTemporaryLocation()
{
    string where = AppContext.BaseDirectory;
    string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    if (where.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) ||
        where.StartsWith(downloads, StringComparison.OrdinalIgnoreCase))
    {
        Ui.Warn($"This program is in {where}.");
        Ui.Info("Your Steam games will start it from there, so they stop working if you delete it. Move it to a");
        Ui.Info("permanent folder (for example %LOCALAPPDATA%\\SteamLibraryHub) and run the sync again from there.");
    }
}
