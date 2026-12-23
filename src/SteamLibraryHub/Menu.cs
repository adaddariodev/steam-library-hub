using System.Text.Json;
using System.Text.Json.Nodes;
using SteamLibraryHub.Library;

namespace SteamLibraryHub;

/// <summary>The choices made in the menu, remembered in %LOCALAPPDATA%\SteamLibraryHub\settings.json.</summary>
public sealed class Settings
{
    public HashSet<GameSource> Sources { get; set; } = new(SyncOptions.AllSources);
    /// <summary>"All of them" was picked: launchers added in a later version are synced too. Emulator games don't count:
    /// they have their own question.</summary>
    public bool AllSources => Sources.Where(x => x != GameSource.Emulator).ToHashSet().SetEquals(SyncOptions.AllSources);
    public bool OneCopy { get; set; }
    public string? SteamApiKey { get; set; }
    /// <summary>The menu offered the API key once and you pressed Enter: don't ask every time.</summary>
    public bool SteamApiKeyDeclined { get; set; }
    /// <summary>The folders with your ROMs, for emulator games (on when <see cref="Sources"/> has <see cref="GameSource.Emulator"/>).</summary>
    public List<string> RomFolders { get; set; } = new();
    /// <summary>More folders to look for emulators in (--emulators-folder, or chosen when one wasn't found).</summary>
    public List<string> EmulatorFolders { get; set; } = new();
    /// <summary>SteamGridDB API key, for the artwork of emulator games.</summary>
    public string? SteamGridDbKey { get; set; }
    public bool SteamGridDbKeyDeclined { get; set; }

    private static string PathIn(string dir) => System.IO.Path.Combine(dir, "settings.json");

    public static Settings Load(string dir)
    {
        var s = new Settings();
        try
        {
            if (!File.Exists(PathIn(dir)) || JsonNode.Parse(File.ReadAllText(PathIn(dir))) is not JsonObject o) return s;
            if (o["sources"] is JsonArray arr)
            {
                var parsed = arr.Select(x => Menu.ParseSourceName((string?)x)).OfType<GameSource>().ToHashSet();
                if (parsed.Count > 0 || arr.Count == 0) s.Sources = parsed; // empty: every launcher was removed from the menu
            }
            // "All of them" stays all of them when a launcher is added: "all": true since 0.9; before 0.9 (no "all"
            // yet), the three launchers of the time were all of them.
            bool emulators = s.Sources.Contains(GameSource.Emulator);
            bool all = o["all"] is JsonValue a && a.TryGetValue<bool>(out var allValue)
                ? allValue
                : s.Sources.Where(x => x != GameSource.Emulator).ToHashSet().SetEquals(new[] { GameSource.Ubisoft, GameSource.EA, GameSource.Epic });
            if (all) s.Sources = new HashSet<GameSource>(SyncOptions.AllSources);
            if (emulators) s.Sources.Add(GameSource.Emulator);
            if (o["oneCopy"] is JsonValue one && one.TryGetValue<bool>(out var b)) s.OneCopy = b;
            if (o["steamApiKey"] is JsonValue k && k.TryGetValue<string>(out var key) && key.Length > 0) s.SteamApiKey = key;
            if (o["steamApiKeyDeclined"] is JsonValue d && d.TryGetValue<bool>(out var dec)) s.SteamApiKeyDeclined = dec;
            s.RomFolders = Strings(o["romFolders"]);
            s.EmulatorFolders = Strings(o["emulatorFolders"]);
            if (o["steamGridDbKey"] is JsonValue g && g.TryGetValue<string>(out var sgdb) && sgdb.Length > 0) s.SteamGridDbKey = sgdb;
            if (o["steamGridDbKeyDeclined"] is JsonValue gd && gd.TryGetValue<bool>(out var gdec)) s.SteamGridDbKeyDeclined = gdec;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return s;
    }

    private static List<string> Strings(JsonNode? node) => node is JsonArray a
        ? a.Select(x => x is JsonValue v && v.TryGetValue<string>(out var t) ? t : null).OfType<string>().Where(t => t.Length > 0).ToList()
        : new List<string>();

    private static JsonArray Array(IEnumerable<string> items) => new(items.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());

    /// <summary>False when the file couldn't be written (the reason is shown).</summary>
    public bool Save(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var o = new JsonObject
            {
                ["sources"] = Array(SyncOptions.SourceOrder.Append(GameSource.Emulator).Where(Sources.Contains)
                    .Select(LibraryGame.SourceKey)),
                ["all"] = AllSources,
                ["oneCopy"] = OneCopy,
                ["steamApiKey"] = SteamApiKey,
                ["steamApiKeyDeclined"] = SteamApiKeyDeclined,
                ["romFolders"] = Array(RomFolders),
                ["emulatorFolders"] = Array(EmulatorFolders),
                ["steamGridDbKey"] = SteamGridDbKey,
                ["steamGridDbKeyDeclined"] = SteamGridDbKeyDeclined,
            };
            var tmp = PathIn(dir) + ".tmp";
            File.WriteAllText(tmp, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, PathIn(dir), overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not save your choices: {ex.Message}");
            return false;
        }
    }
}

/// <summary>The answers to the first question of a run started by hand.</summary>
public enum StartChoice { Sync, RemoveLauncher, RestoreAll, Exit }

/// <summary>The questions asked before a sync started by hand (typed numbers, Enter keeps the last choice).</summary>
public static class Menu
{
    /// <summary>The first question of a run started by hand. Enter syncs; R (the only way to the restore up to 0.11.0) still works.</summary>
    public static StartChoice AskStart(TextReader input, TextWriter output)
    {
        Ui.Section(output, "What do you want to do?");
        output.WriteLine("  1. Sync my games to Steam");
        output.WriteLine("  2. Remove one launcher's games from Steam (for example only EA, or only Epic Games)");
        output.WriteLine("  3. Undo everything: remove all this tool added, and restore Steam as it was");
        output.WriteLine("  4. Exit");
        output.WriteLine();
        output.WriteLine("  Choices 2 and 3 first show what would be removed, and ask before changing anything.");
        while (true)
        {
            output.Write("  Type a number and press Enter. Just Enter syncs [1]: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return StartChoice.Sync; }
            switch (line.Trim().ToUpperInvariant())
            {
                case "" or "1": return StartChoice.Sync;
                case "2": return StartChoice.RemoveLauncher;
                case "3" or "R": return StartChoice.RestoreAll;
                case "4": return StartChoice.Exit;
            }
            output.WriteLine("  Please type 1, 2, 3 or 4. You choose the launchers to sync in the next step.");
        }
    }

    /// <summary>Which launchers' games to take out of Steam, from those that have games there. Null: go back.</summary>
    public static HashSet<GameSource>? AskRemove(IReadOnlyDictionary<GameSource, int> games, TextReader input, TextWriter output)
    {
        Ui.Section(output, "Remove one launcher's games from Steam");
        var present = SyncOptions.SourceOrder.Append(GameSource.Emulator).Where(s => games.GetValueOrDefault(s) > 0).ToList();
        if (present.Count == 0)
        {
            Ui.Ok(output, "There is nothing to remove: this tool has no games in Steam.");
            return null;
        }
        output.WriteLine("  Its games leave Steam, and the next syncs leave them out until you pick that launcher again.");
        output.WriteLine("  Nothing is uninstalled from this PC.");
        output.WriteLine();
        for (int i = 0; i < present.Count; i++)
        {
            var name = present[i] == GameSource.Emulator ? "Emulator games" : LibraryGame.LauncherLabel(present[i]);
            int n = games[present[i]];
            output.WriteLine($"  {i + 1}. {name,-16} {n} {(n == 1 ? "game" : "games")} in Steam");
        }
        output.WriteLine();
        while (true)
        {
            output.Write($"  Type a number{(present.Count > 1 ? " (or several, for example 1 2)" : "")} and press Enter. Just Enter goes back: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return null; }
            if (line.Trim().Length == 0) return null;
            var digits = line.Where(c => c is not (' ' or ',' or ';' or '.' or '\t')).ToList();
            if (digits.Count > 0 && digits.All(c => c >= '1' && c < '1' + present.Count)) return digits.Select(c => present[c - '1']).ToHashSet();
            output.WriteLine(present.Count == 1 ? "  Please type 1." : $"  Please type numbers from 1 to {present.Count}.");
        }
    }

    /// <summary>The launchers to sync. Enter keeps the last choice, which is none after removing every launcher's games.</summary>
    public static HashSet<GameSource> AskSources(HashSet<GameSource> current, TextReader input, TextWriter output)
    {
        Ui.Section(output, "Which games do you want in Steam?");
        output.WriteLine("  1. Ubisoft Connect games");
        output.WriteLine("  2. EA app games");
        output.WriteLine("  3. Epic Games games (through Heroic)");
        output.WriteLine("  4. GOG games (through Heroic)");
        output.WriteLine("  5. All of them");
        string def = Numbers(current);
        output.WriteLine();
        output.WriteLine($"  Type one or more numbers (for example 1 3) and press Enter.");
        while (true)
        {
            output.Write($"  Just Enter keeps your last choice [{def}]: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return current; }
            if (string.IsNullOrWhiteSpace(line)) return current;
            if (ParseSources(line) is { } chosen) return chosen;
            output.WriteLine("  Please type 1, 2, 3, 4 or 5 (several are fine, for example 1 3).");
        }
    }

    public static bool AskOneCopy(bool current, TextReader input, TextWriter output)
    {
        Ui.Section(output, "Games you own more than once");
        output.WriteLine("  1. Skip games I already have on Steam, and add each game only once");
        output.WriteLine("  2. Add every copy, from every launcher");
        string def = current ? "1" : "2";
        output.WriteLine();
        while (true)
        {
            output.Write($"  Type 1 or 2 and press Enter. Just Enter keeps your last choice [{def}]: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return current; }
            switch (line.Trim())
            {
                case "": return current;
                case "1": return true;
                case "2": return false;
            }
            output.WriteLine("  Please type 1 or 2.");
        }
    }

    /// <summary>Asked once when "one copy" is picked without a key; Enter skips (and isn't asked again).</summary>
    public static string? AskSteamApiKey(TextReader input, TextWriter output)
    {
        Ui.Section(output, "Optional: your whole Steam library");
        output.WriteLine("  Right now the tool only knows the Steam games installed or played on this PC, so it may add");
        output.WriteLine("  a game you already own on Steam. A free Steam Web API key fixes that:");
        output.WriteLine("  get one at https://steamcommunity.com/dev/apikey (any domain name works).");
        output.WriteLine();
        output.Write("  Paste your key and press Enter, or just press Enter to skip: ");
        var line = input.ReadLine()?.Trim();
        return string.IsNullOrEmpty(line) ? null : line;
    }

    /// <summary>
    /// The emulator games question: add the games of a ROM folder or not. Returns whether they are added and the ROM
    /// folders (the ones you had, or the one you chose in the folder window or typed). Enter keeps your last choice.
    /// </summary>
    public static (bool On, List<string> Folders) AskEmulators(bool on, IReadOnlyList<string> folders, TextReader input, TextWriter output,
        Func<string, string, string?> pick)
    {
        var current = folders.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        Ui.Section(output, "Emulator games");
        output.WriteLine("  Games for the emulators on this PC (RetroArch, Dolphin, PCSX2, DuckStation, PPSSPP...), found in your");
        output.WriteLine("  folder of ROMs, in their own \"Emulator\" collection.");
        bool haveFolder = current.Count > 0;
        if (haveFolder)
        {
            output.WriteLine($"  1. Add them, from {string.Join(" and ", current)}");
            output.WriteLine("  2. Add them, from another folder (a folder window opens)");
            output.WriteLine("  3. Don't add emulator games");
        }
        else
        {
            output.WriteLine("  1. Add them (a folder window opens so you can choose the folder with your ROMs)");
            output.WriteLine("  2. Don't add emulator games");
        }
        string off = haveFolder ? "3" : "2";
        string def = on && haveFolder ? "1" : off;
        output.WriteLine();
        while (true)
        {
            output.Write($"  Type {(haveFolder ? "1, 2 or 3" : "1 or 2")} and press Enter. Just Enter keeps your last choice [{def}]: ");
            var line = input.ReadLine();
            var answer = line is null ? def : line.Trim().Length == 0 ? def : line.Trim();
            if (line is null) output.WriteLine();
            if (answer == off) return (false, current);
            if (answer == "1" && haveFolder) return (true, current);
            if (answer == "1" || (answer == "2" && haveFolder))
            {
                var chosen = ChooseFolder("Choose the folder with your ROMs. It can have a folder for each system, such as snes, psx or gc.",
                    "the folder with your ROMs", current.FirstOrDefault() ?? "", input, output, pick);
                if (chosen is not null) return (true, new List<string> { chosen });
                if (line is null) return (on && haveFolder, current);
                continue;
            }
            output.WriteLine($"  Please type {(haveFolder ? "1, 2 or 3" : "1 or 2")}.");
        }
    }

    /// <summary>The folder window, then the console when it's closed. Null when you skip.</summary>
    internal static string? ChooseFolder(string windowTitle, string what, string initial, TextReader input, TextWriter output,
        Func<string, string, string?> pick)
    {
        output.WriteLine("  A folder window is open (if you don't see it, look behind this window or in the taskbar).");
        var chosen = pick(windowTitle, initial);
        while (true)
        {
            if (chosen is null)
            {
                output.Write($"  No folder chosen in the window. Type {what}, or just press Enter to go back: ");
                var line = input.ReadLine();
                if (line is null) { output.WriteLine(); return null; }
                chosen = line.Trim().Trim('"');
                if (chosen.Length == 0) return null;
            }
            if (Path.IsPathFullyQualified(chosen) && Directory.Exists(chosen))
            {
                output.WriteLine($"  Folder: {chosen}");
                return Path.TrimEndingDirectorySeparator(chosen);
            }
            output.WriteLine($"  {chosen} isn't a folder on this PC. Please give its full path, for example D:\\ROMs.");
            chosen = null;
        }
    }

    /// <summary>Asked once when emulator games are on without a SteamGridDB key; Enter skips (and isn't asked again).</summary>
    public static string? AskSteamGridDbKey(TextReader input, TextWriter output)
    {
        Ui.Section(output, "Optional: artwork for your emulator games");
        output.WriteLine("  Emulator games aren't sold on Steam, so their covers, banners, logos and icons come from SteamGridDB,");
        output.WriteLine("  a free community site. It needs a free API key:");
        output.WriteLine("    1. Sign in at https://www.steamgriddb.com (with your Steam account).");
        output.WriteLine("    2. Open https://www.steamgriddb.com/profile/preferences/api and copy your API key.");
        output.WriteLine("  Without it, only games that are also sold on Steam get images.");
        output.WriteLine();
        output.Write("  Paste your key and press Enter, or just press Enter to skip: ");
        var line = input.ReadLine()?.Trim();
        return string.IsNullOrEmpty(line) ? null : line;
    }

    /// <summary>"1 3", "1,3", "13" → Ubisoft + Epic; "4" → GOG; "5" anywhere → all. Null when it isn't a valid answer.</summary>
    public static HashSet<GameSource>? ParseSources(string line)
    {
        var result = new HashSet<GameSource>();
        foreach (var c in line)
        {
            switch (c)
            {
                case '1': result.Add(GameSource.Ubisoft); break;
                case '2': result.Add(GameSource.EA); break;
                case '3': result.Add(GameSource.Epic); break;
                case '4': result.Add(GameSource.Gog); break;
                case '5': result.UnionWith(SyncOptions.AllSources); break;
                case ' ' or ',' or ';' or '.' or '\t': break;
                default: return null;
            }
        }
        return result.Count > 0 ? result : null;
    }

    /// <summary>For --sources: "epic,ubisoft", "ea", "gog", "all".</summary>
    public static HashSet<GameSource>? ParseSourceList(string value)
    {
        var result = new HashSet<GameSource>();
        foreach (var part in value.Split(new[] { ',', ';', ' ', '+' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Equals("all", StringComparison.OrdinalIgnoreCase)) { result.UnionWith(SyncOptions.AllSources); continue; }
            if (ParseSourceName(part) is not { } s) return null;
            result.Add(s);
        }
        return result.Count > 0 ? result : null;
    }

    internal static GameSource? ParseSourceName(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "epic" or "egs" or "heroic" or "3" => GameSource.Epic,
        "ubisoft" or "uplay" or "ubisoftconnect" or "1" => GameSource.Ubisoft,
        "ea" or "origin" or "eaapp" or "2" => GameSource.EA,
        "gog" or "goggalaxy" or "galaxy" or "4" => GameSource.Gog,
        "emulator" or "emulators" or "emu" or "roms" => GameSource.Emulator,
        _ => null,
    };

    private static string Numbers(IReadOnlySet<GameSource> s) =>
        s.Count == 0 ? "none" : s.SetEquals(SyncOptions.AllSources) ? "5"
            : string.Join(" ", new[] { (GameSource.Ubisoft, "1"), (GameSource.EA, "2"), (GameSource.Epic, "3"), (GameSource.Gog, "4") }
                .Where(x => s.Contains(x.Item1)).Select(x => x.Item2));
}
