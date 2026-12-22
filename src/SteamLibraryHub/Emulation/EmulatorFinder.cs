using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace SteamLibraryHub.Emulation;

/// <summary>How one game is started: the emulator's exe, and for RetroArch the core's dll.</summary>
public sealed record EmulatorCommand(EmulatorInfo Emulator, string Exe, string? Core)
{
    /// <summary>"RetroArch (core snes9x)", "Dolphin".</summary>
    public string Describe => Core is null ? Emulator.Name : $"{Emulator.Name} (core {CoreName(Core)})";

    /// <summary>The emulator's arguments for this game, one per item (no quoting needed).</summary>
    public List<string> ArgumentsFor(string romPath) =>
        Emulator.Args.Select(a => a.Replace("{rom}", romPath).Replace("{core}", Core ?? "")).ToList();

    internal static string CoreName(string dll)
    {
        var name = Path.GetFileNameWithoutExtension(dll);
        return name.EndsWith("_libretro", StringComparison.OrdinalIgnoreCase) ? name[..^"_libretro".Length] : name;
    }
}

/// <summary>
/// The emulators found on this PC (emulator id → exe), remembered in %LOCALAPPDATA%\SteamLibraryHub\emulators.json so
/// pressing Play in Steam doesn't search the PC again.
/// </summary>
public sealed class FoundEmulators
{
    public Dictionary<string, string> Exes { get; } = new(StringComparer.Ordinal);

    private static string PathIn(string dir) => Path.Combine(dir, "emulators.json");

    /// <summary>The best emulator on this PC for the system, or null. RetroArch counts only with one of the system's cores.</summary>
    public EmulatorCommand? For(GameSystem system)
    {
        foreach (var choice in system.Emulators)
        {
            if (!Exes.TryGetValue(choice.EmulatorId, out var exe) || !File.Exists(exe)) continue;
            var emulator = EmulatorCatalog.Emulator(choice.EmulatorId);
            if (choice.Cores.Length == 0) return new EmulatorCommand(emulator, exe, null);
            var cores = Path.Combine(Path.GetDirectoryName(exe)!, "cores");
            foreach (var core in choice.Cores)
            {
                var dll = Path.Combine(cores, $"{core}_libretro.dll");
                if (File.Exists(dll)) return new EmulatorCommand(emulator, exe, dll);
            }
        }
        return null;
    }

    /// <summary>What to install for a system that has no emulator on this PC, for the warning.</summary>
    public string Advice(GameSystem system)
    {
        var first = system.Emulators[0];
        var standalone = system.Emulators.FirstOrDefault(c => c.Cores.Length == 0);
        var retroarch = system.Emulators.FirstOrDefault(c => c.Cores.Length > 0);
        bool haveRetroArch = Exes.TryGetValue(EmulatorCatalog.RetroArch, out var ra) && File.Exists(ra);
        string Named(EmulatorChoice c)
        {
            var e = EmulatorCatalog.Emulator(c.EmulatorId);
            return e.Download is null ? e.Name : $"{e.Name} ({e.Download})";
        }
        if (retroarch is not null && haveRetroArch)
            return $"In RetroArch, download the {retroarch.Cores[0]} core (Main Menu > Load Core > Download a Core)" +
                   (standalone is not null ? $", or install {Named(standalone)}" : "");
        if (first.Cores.Length > 0)
            return $"Install {Named(first)} and its {first.Cores[0]} core" + (standalone is not null ? $", or {Named(standalone)}" : "");
        return $"Install {Named(first)}" + (retroarch is not null ? $", or RetroArch with its {retroarch.Cores[0]} core" : "");
    }

    public static FoundEmulators Load(string stateDir)
    {
        var found = new FoundEmulators();
        try
        {
            if (File.Exists(PathIn(stateDir)) && JsonNode.Parse(File.ReadAllText(PathIn(stateDir)))?["emulators"] is JsonObject o)
                foreach (var (id, v) in o)
                    if (EmulatorCatalog.FindEmulator(id) is not null && v is JsonValue jv && jv.TryGetValue<string>(out var exe) && exe.Length > 0)
                        found.Exes[id] = exe;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return found;
    }

    public void Save(string stateDir)
    {
        try
        {
            Directory.CreateDirectory(stateDir);
            var o = new JsonObject();
            foreach (var (id, exe) in Exes.OrderBy(k => k.Key, StringComparer.Ordinal)) o[id] = exe;
            var tmp = PathIn(stateDir) + ".tmp";
            File.WriteAllText(tmp, new JsonObject { ["emulators"] = o }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, PathIn(stateDir), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not save the emulators found: {ex.Message}");
        }
    }
}

/// <summary>
/// Looks for the emulators of <see cref="EmulatorCatalog"/> by their exe names, in this order: the folders you named
/// (--emulators-folder, or chosen in the menu), the folders next to your ROM folder whose name says "emu..." or an
/// emulator's name (RetroBat, LaunchBox, EmuDeck layouts), then on this PC: Program Files, AppData (EmuDeck keeps its
/// emulators in %APPDATA%\EmuDeck\Emulators), your user folder, Downloads and Desktop, the top folders of every drive
/// (C:\RetroArch-Win64, D:\Emulators...), Scoop and winget packages, Steam's own RetroArch, and the install folders
/// in Windows' installed-programs list. Only folders named like an emulator are searched, a few levels deep, so
/// it stays quick. The first copy found of each emulator is used.
/// </summary>
public static class EmulatorFinder
{
    private static readonly string[] Hints =
    {
        "emu", "retroarch", "retrobat", "launchbox", "dolphin", "pcsx2", "duckstation", "ppsspp", "rpcs3", "ryujinx", "ryubing",
        "eden", "citron", "sudachi", "suyu", "yuzu", "azahar", "lime3ds", "citra", "melonds", "mgba", "xenia", "flycast",
        "redream", "project64", "rmg", "mupen", "mesen", "snes9x",
    };

    private static readonly EnumerationOptions Listing = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.System,
    };

    private static readonly Dictionary<string, string> ExeToId = EmulatorCatalog.Emulators
        .SelectMany(e => e.ExeNames.Select(n => (Name: n.ToLowerInvariant(), e.Id)))
        .GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

    internal static bool LooksLikeEmulatorFolder(string name)
    {
        var n = name.ToLowerInvariant();
        return Hints.Any(n.Contains);
    }

    /// <param name="emulatorFolders">Folders you named: searched first and deepest.</param>
    /// <param name="romFolders">Your ROM folders: emulator folders next to them are searched too.</param>
    /// <param name="searchThisPc">Also search the usual places on this PC (off in tests).</param>
    public static FoundEmulators Find(IEnumerable<string> emulatorFolders, IEnumerable<string> romFolders, bool searchThisPc = true)
    {
        var found = new FoundEmulators();
        var budget = new Budget(40_000);
        foreach (var folder in emulatorFolders.Where(Directory.Exists)) Search(folder, 4, found, budget);
        foreach (var rom in romFolders.Where(Directory.Exists))
        {
            var full = Path.GetFullPath(rom).TrimEnd('\\', '/');
            foreach (var near in new[] { full, Path.GetDirectoryName(full) }.OfType<string>())
                foreach (var dir in Children(near).Where(d => LooksLikeEmulatorFolder(Path.GetFileName(d))))
                    Search(dir, 3, found, budget);
        }
        if (searchThisPc && OperatingSystem.IsWindows()) SearchThisPc(found, budget);
        return found;
    }

    [SupportedOSPlatform("windows")]
    private static void SearchThisPc(FoundEmulators found, Budget budget)
    {
        string Env(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        var profile = Env(Environment.SpecialFolder.UserProfile);
        var local = Env(Environment.SpecialFolder.LocalApplicationData);
        var places = new List<string>
        {
            Env(Environment.SpecialFolder.ProgramFiles), Env(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(local, "Programs"), Env(Environment.SpecialFolder.ApplicationData), local,
            profile, Path.Combine(profile, "Downloads"), Env(Environment.SpecialFolder.DesktopDirectory),
            Env(Environment.SpecialFolder.MyDocuments),
            Path.Combine(profile, "scoop", "apps"), @"C:\ProgramData\scoop\apps",
            Path.Combine(local, "Microsoft", "WinGet", "Packages"),
        };
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            places.Add(drive.RootDirectory.FullName);
            places.Add(Path.Combine(drive.RootDirectory.FullName, "Games"));
        }
        foreach (var lib in SteamLibraries()) places.Add(Path.Combine(lib, "steamapps", "common"));
        foreach (var place in places.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var dir in Children(place).Where(d => LooksLikeEmulatorFolder(Path.GetFileName(d))))
                Search(dir, 3, found, budget);
        foreach (var dir in InstalledProgramFolders()) Search(dir, 2, found, budget);
    }

    /// <summary>Looks for emulator exes in <paramref name="dir"/> and its subfolders, <paramref name="depth"/> levels down.</summary>
    private static void Search(string dir, int depth, FoundEmulators found, Budget budget)
    {
        if (!budget.Take()) return;
        try
        {
            foreach (var exe in Directory.EnumerateFiles(dir, "*.exe", Listing))
                if (ExeToId.TryGetValue(Path.GetFileName(exe), out var id) && !found.Exes.ContainsKey(id))
                    found.Exes[id] = Path.GetFullPath(exe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return; }
        if (depth <= 0) return;
        foreach (var sub in Children(dir))
        {
            var name = Path.GetFileName(sub);
            if (name.StartsWith('.') || name.Equals("cores", StringComparison.OrdinalIgnoreCase)) continue;
            Search(sub, depth - 1, found, budget);
        }
    }

    private static IEnumerable<string> Children(string dir)
    {
        try { return Directory.Exists(dir) ? Directory.EnumerateDirectories(dir, "*", Listing).ToList() : new List<string>(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return Array.Empty<string>(); }
    }

    /// <summary>Steam library folders, from Steam's steamapps\libraryfolders.vdf ("path" lines).</summary>
    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> SteamLibraries()
    {
        var list = new List<string>();
        try
        {
            var steam = Steam.SteamInstall.Locate(null);
            list.Add(steam.RootDir);
            var vdf = Path.Combine(steam.RootDir, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\""))
                    list.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return list;
    }

    /// <summary>Install folders of emulators in Windows' installed-programs list (InstallLocation, or the folder of DisplayIcon).</summary>
    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> InstalledProgramFolders()
    {
        var dirs = new List<string>();
        const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(Uninstall);
                if (key is null) continue;
                foreach (var name in key.GetSubKeyNames())
                {
                    using var app = key.OpenSubKey(name);
                    if (app?.GetValue("DisplayName") is not string display || !LooksLikeEmulatorFolder(display)) continue;
                    if (app.GetValue("InstallLocation") is string loc && loc.Trim('"').Length > 3) dirs.Add(loc.Trim('"'));
                    else if (app.GetValue("DisplayIcon") is string icon && Setup.ExeOf(icon.Split(',')[0]) is { } exe) dirs.Add(Path.GetDirectoryName(exe)!);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        return dirs.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A cap on folders looked at, so a huge disk can't make the search slow.</summary>
    private sealed class Budget
    {
        private int _left;
        public Budget(int folders) { _left = folders; }
        public bool Take() => _left-- > 0;
    }
}
