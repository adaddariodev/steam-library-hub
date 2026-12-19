using HeroicSteamSync;
using HeroicSteamSync.Heroic;
using HeroicSteamSync.Library;
using HeroicSteamSync.Steam;

string Usage = $"""
HeroicSteamSync {AppInfo.Version} - your games from Epic and GOG (via Heroic), Ubisoft Connect and the EA app in Steam.

Usage:
  HeroicSteamSync [sync] [options]   Add your games to Steam / update them (default command)
  HeroicSteamSync list   [options]   Show the games found in each launcher
  HeroicSteamSync restore [options]  Remove everything this tool added to Steam and this PC (its games,
                                     collections, images, notes and files), and restore Steam as it was
  HeroicSteamSync play <link>        What the Steam shortcuts run: heroic:// (installs the Epic game if
                                     needed, or has Heroic install the GOG game, then starts it),
                                     uplay:// or origin2:// links

When started by hand, sync first asks which launchers to sync (or R to restore Steam instead) and
whether to skip games you already have on Steam. Pressing Enter keeps your last answer. These options
answer instead:
  --sources <list>              epic, gog, ubisoft, ea or all, comma separated (menu choices 3, 4, 1, 2, 5)
  --one-copy                    Only games you don't have on Steam, one copy of each game
  --all-copies                  Every copy from every launcher
  --steam-api-key <key>         Check your whole Steam library (https://steamcommunity.com/dev/apikey);
                                saved for next time. Without it: the Steam games installed or played on this PC
  --no-menu                     Don't ask; use the last answers (default: all launchers, all copies)

Sync options:
  --dry-run                     Show what would change; write nothing
  --no-restart-steam            If Steam is open, stop instead of closing and restarting it
  --hide-uninstalled-in <name>  Also keep not-installed games out of this collection of yours
                                (can be repeated). Your dynamic "Installed" collection is always handled.
  --keep-uninstalled-in-installed  Don't touch your "Installed" collection
  --collection <name>           Name of the collection with all Epic games (default "Epic Games")
  --no-collection               Don't create or update any collection (Epic Games, GOG, Ubisoft, EA)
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

Restore options (also --dry-run, --no-restart-steam, --user, --steam-path):
  --yes                         Don't ask before removing (needed when nobody can answer, e.g. a script)
  --no-backup                   Don't keep a zip of what is removed (by default it goes to Documents)
  Without --user, every Steam account on this PC is restored.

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
if (command is "sync" or "list" or "restore" && !noPause && ConsoleLog.StartedByDoubleClick())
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
        var options = new RestoreOptions { DryRun = dryRun, Yes = yes, RestartSteam = !noRestart, Backup = !noBackup };
        return Restore.Run(steam, users, options, interactive ? Console.In : null);
    }

    HeroicInstall? TryHeroic(bool required)
    {
        try { return HeroicInstall.Locate(heroicExe, heroicData); }
        catch (FileNotFoundException) when (!required) { return null; }
    }

    if (command == "play")
    {
        var link = argsList.FirstOrDefault(a => a.Contains("://", StringComparison.Ordinal));
        if (link is null) { Console.Error.WriteLine("play needs a heroic://, uplay:// or origin2:// link."); return 1; }
        if (link.StartsWith("heroic://", StringComparison.Ordinal)) return Launcher.Play(TryHeroic(required: true)!, link);
        return Launcher.PlayUrl(link);
    }

    if (argsList.Count > 0) { Console.Error.WriteLine($"Unknown argument(s): {string.Join(" ", argsList)}\n\n{Usage}"); return 1; }

    if (command == "restore") return RunRestore(interactive: !Console.IsInputRedirected);

    if (command == "list")
    {
        var heroicForList = TryHeroic(required: false);
        var listOptions = new SyncOptions();
        using var web = new SteamStore(listOptions.StateDir);
        var all = Sync.ReadLibrary(heroicForList, listOptions, web.Get, out var summary, out _);
        foreach (var g in all.OrderBy(g => g.Source).ThenBy(g => g.Title, StringComparer.OrdinalIgnoreCase))
        {
            string state = g.IsInstalled ? "[installed]" : "[ owned   ]";
            string extra = g.IsApp ? "  (app, not synced)" : g.FromEpic && g.Source != GameSource.Epic ? $"  (Epic, runs in {LibraryGame.LauncherLabel(g.Source)})" : "";
            Console.WriteLine($"{state} {LibraryGame.LauncherLabel(g.Source),-15} {g.Title}  ({g.Key}){extra}");
        }
        if (heroicForList is null) Console.WriteLine("Heroic isn't installed, so no Epic or GOG games are listed.");
        Console.WriteLine(summary);
        return 0;
    }
    if (command != "sync") { Console.Error.WriteLine($"Unknown command '{command}'.\n\n{Usage}"); return 1; }

    // ---- the menu: which launchers, and one copy or every copy
    string stateDir = SyncOptions.DefaultStateDir();
    var settings = Settings.Load(stateDir);
    bool interactive = !noMenu && !Console.IsInputRedirected;
    HashSet<GameSource> sources;
    if (sourcesArg is not null)
        sources = Menu.ParseSourceList(sourcesArg) ?? throw new ArgumentException("--sources takes epic, gog, ubisoft, ea or all, comma separated.");
    else if (!interactive) sources = settings.Sources;
    else if (Menu.AskSources(settings.Sources, Console.In, Console.Out) is { } picked) sources = picked;
    else return RunRestore(interactive: true); // R: remove everything instead of syncing
    bool oneCopy = oneCopyFlag ? true
        : allCopiesFlag ? false
        : interactive ? Menu.AskOneCopy(settings.OneCopy, Console.In, Console.Out) : settings.OneCopy;
    if (apiKeyArg is not null) settings.SteamApiKey = string.IsNullOrWhiteSpace(apiKeyArg) ? null : apiKeyArg.Trim();
    if (oneCopy && settings.SteamApiKey is null && interactive && !settings.SteamApiKeyDeclined)
    {
        var key = Menu.AskSteamApiKey(Console.In, Console.Out);
        if (key is null) settings.SteamApiKeyDeclined = true; else settings.SteamApiKey = key;
    }
    settings.Sources = sources;
    settings.OneCopy = oneCopy;
    if (!dryRun) settings.Save(stateDir);

    // ---- are the picked launchers installed and signed in? Offers to install / open them when started by hand.
    sources = Setup.Ensure(sources, s => Setup.Check(s, heroicExe, heroicData, stateDir), Setup.InstallWithWinget,
        s => Setup.Open(s, heroicExe, heroicData), interactive ? Console.In : null, Console.Out);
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

static void WarnIfTemporaryLocation()
{
    string where = AppContext.BaseDirectory;
    string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    if (where.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) ||
        where.StartsWith(downloads, StringComparison.OrdinalIgnoreCase))
    {
        Ui.Warn($"This program is in {where}.");
        Ui.Info("Your Steam games will start it from there, so they stop working if you delete it. Move it to a");
        Ui.Info("permanent folder (for example %LOCALAPPDATA%\\HeroicSteamSync) and run the sync again from there.");
    }
}
