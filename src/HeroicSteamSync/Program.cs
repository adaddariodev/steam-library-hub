using HeroicSteamSync;
using HeroicSteamSync.Heroic;
using HeroicSteamSync.Steam;

const string Usage = """
HeroicSteamSync 0.5 - every game in your Epic library (via Heroic) in Steam, installed or not.

Usage:
  HeroicSteamSync [sync] [options]   Add your Epic games to Steam / update them (default command)
  HeroicSteamSync list   [options]   Show your Epic library and what is installed
  HeroicSteamSync play <heroic-link> What the Steam shortcuts run: installs the game if needed, then starts it

Sync options:
  --dry-run                     Show what would change; write nothing
  --no-restart-steam            If Steam is open, stop instead of closing and restarting it
  --hide-uninstalled-in <name>  Also keep not-installed Epic games out of this collection of yours
                                (can be repeated). Your dynamic "Installed" collection is always handled.
  --keep-uninstalled-in-installed  Don't touch your "Installed" collection
  --collection <name>           Name of the collection with all Epic games (default "Epic Games")
  --no-collection               Don't create or update that collection
  --no-store-notes              Don't add the "Steam Store" link note to the games
  --no-pause                    Don't wait for Enter at the end when started by double-click
  --include-third-party         Also add Epic games that need the EA app or Ubisoft Connect
  --prune                       Remove Epic shortcuts for games no longer in your library
  --no-art                      Don't download library images
  --redownload-images           Download all images again (images you changed in Steam are still kept)
  --direct-heroic               Point shortcuts straight at Heroic (no install from Steam)
  --user <accountId>            Steam user (folder name under Steam\userdata)
  --steam-path <dir>            Steam folder (default: from the registry)
  --heroic-exe <file>           Heroic.exe (default: found automatically)
  --heroic-data <dir>           Heroic data folder (default: %APPDATA%\heroic)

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
using var log = command == "sync" ? ConsoleLog.Start() : null;
int exitCode = await RunAsync();
if (command is "sync" or "list" && !noPause && ConsoleLog.StartedByDoubleClick())
{
    Console.WriteLine(log is null ? "\nPress Enter to close." : $"\nLog saved to {log.Path}. Press Enter to close.");
    Console.ReadLine();
}
return exitCode;

async Task<int> RunAsync()
{
try
{
    if (command is "help" or "-h" or "--help" || Flag("--help") || Flag("-h")) { Console.WriteLine(Usage); return 0; }

    bool dryRun = Flag("--dry-run");
    Flag("--restart-steam"); // still accepted: restarting Steam is now the default
    bool noRestart = Flag("--no-restart-steam");
    bool noNotes = Flag("--no-store-notes");
    bool thirdParty = Flag("--include-third-party");
    bool prune = Flag("--prune");
    bool noArt = Flag("--no-art");
    bool redownload = Flag("--redownload-images");
    bool noCollection = Flag("--no-collection");
    bool directHeroic = Flag("--direct-heroic");
    string? collection = Value("--collection");
    bool keepInInstalled = Flag("--keep-uninstalled-in-installed");
    var hideIn = new List<string>();
    for (string? h; (h = Value("--hide-uninstalled-in")) is not null;) hideIn.Add(h);
    string? user = Value("--user");
    string? steamPath = Value("--steam-path");
    string? heroicExe = Value("--heroic-exe");
    string? heroicData = Value("--heroic-data");

    var heroic = HeroicInstall.Locate(heroicExe, heroicData);

    if (command == "play")
    {
        var link = argsList.FirstOrDefault(a => a.StartsWith("heroic://", StringComparison.Ordinal));
        if (link is null) { Console.Error.WriteLine("play needs a heroic://launch?appName=...&runner=legendary link."); return 1; }
        return Launcher.Play(heroic, link);
    }

    if (argsList.Count > 0) { Console.Error.WriteLine($"Unknown argument(s): {string.Join(" ", argsList)}\n\n{Usage}"); return 1; }

    if (command == "list")
    {
        var installed = File.Exists(heroic.InstalledJsonPath) ? heroic.ReadInstalled().Keys.ToHashSet() : null;
        var lib = heroic.ReadLibrary().Where(g => !g.IsDlc).OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var g in lib)
        {
            bool isInstalled = installed?.Contains(g.AppName) ?? g.IsInstalled;
            Console.WriteLine($"{(isInstalled ? "[installed]" : "[ owned   ]")} {g.Title}  ({g.AppName}){(g.ThirdPartyManagedApp is null ? "" : $"  needs {g.ThirdPartyManagedApp}")}");
        }
        Console.WriteLine($"{lib.Count} games.");
        return 0;
    }
    if (command != "sync") { Console.Error.WriteLine($"Unknown command '{command}'.\n\n{Usage}"); return 1; }

    var target = directHeroic ? ShortcutTarget.DirectHeroic(heroic) : ShortcutTarget.Self();
    WarnIfTemporaryLocation(target);

    var steam = SteamInstall.Locate(steamPath);
    var steamUser = steam.SelectUser(user);
    var options = new SyncOptions
    {
        DryRun = dryRun,
        RestartSteam = !noRestart,
        StoreNotes = !noNotes,
        IncludeThirdParty = thirdParty,
        Prune = prune,
        Artwork = !noArt,
        RedownloadImages = redownload,
        CollectionName = noCollection ? null : (collection ?? "Epic Games"),
        HideUninstalledInInstalled = !keepInInstalled,
        HideUninstalledIn = hideIn.Where(h => !h.Equals(SyncOptions.InstalledCollectionName, StringComparison.OrdinalIgnoreCase) || keepInInstalled).ToList(),
        Target = target,
    };
    return await Sync.RunAsync(heroic, steam, steamUser, options);
}
catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or InvalidOperationException
                              or InvalidDataException or ArgumentException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    if (command == "play") { Console.Error.WriteLine("\nPress Enter to close."); Console.ReadLine(); }
    return 1;
}

}

static void WarnIfTemporaryLocation(ShortcutTarget target)
{
    string where = AppContext.BaseDirectory;
    string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    if (where.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) ||
        where.StartsWith(downloads, StringComparison.OrdinalIgnoreCase))
        Console.WriteLine($"Note: your Steam shortcuts will run this program from {where}. Move it somewhere permanent " +
                          "(e.g. %LOCALAPPDATA%\\HeroicSteamSync) and sync again from there, or the shortcuts break if you delete it.");
}
