using System.Text.Json;
using System.Text.Json.Nodes;
using HeroicSteamSync.Library;

namespace HeroicSteamSync;

/// <summary>The choices made in the menu, remembered in %LOCALAPPDATA%\HeroicSteamSync\settings.json.</summary>
public sealed class Settings
{
    public HashSet<GameSource> Sources { get; set; } = new(SyncOptions.AllSources);
    public bool OneCopy { get; set; }
    public string? SteamApiKey { get; set; }
    /// <summary>The menu offered the API key once and you pressed Enter: don't ask every time.</summary>
    public bool SteamApiKeyDeclined { get; set; }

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
                if (parsed.Count > 0) s.Sources = parsed;
            }
            if (o["oneCopy"] is JsonValue one && one.TryGetValue<bool>(out var b)) s.OneCopy = b;
            if (o["steamApiKey"] is JsonValue k && k.TryGetValue<string>(out var key) && key.Length > 0) s.SteamApiKey = key;
            if (o["steamApiKeyDeclined"] is JsonValue d && d.TryGetValue<bool>(out var dec)) s.SteamApiKeyDeclined = dec;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return s;
    }

    public void Save(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var o = new JsonObject
            {
                ["sources"] = new JsonArray(new[] { GameSource.Ubisoft, GameSource.EA, GameSource.Epic }.Where(Sources.Contains)
                    .Select(x => (JsonNode)JsonValue.Create(LibraryGame.SourceKey(x))!).ToArray()),
                ["oneCopy"] = OneCopy,
                ["steamApiKey"] = SteamApiKey,
                ["steamApiKeyDeclined"] = SteamApiKeyDeclined,
            };
            var tmp = PathIn(dir) + ".tmp";
            File.WriteAllText(tmp, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, PathIn(dir), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not save your choices: {ex.Message}");
        }
    }
}

/// <summary>The questions asked before a sync started by hand (typed numbers, Enter keeps the last choice).</summary>
public static class Menu
{
    public static HashSet<GameSource> AskSources(HashSet<GameSource> current, TextReader input, TextWriter output)
    {
        output.WriteLine();
        output.WriteLine("How do you want to sync your games?");
        output.WriteLine("  1. Agree to sync games from Ubisoft Connect");
        output.WriteLine("  2. Agree to sync games from EA App");
        output.WriteLine("  3. Agree to sync games from Epic Games Launcher");
        output.WriteLine("  4. Sync all");
        string def = Numbers(current);
        while (true)
        {
            output.Write($"Type the number(s) of your choice, e.g. 1 3, then press Enter [{def}]: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return current; }
            if (string.IsNullOrWhiteSpace(line)) return current;
            if (ParseSources(line) is { } chosen) return chosen;
            output.WriteLine("Please type 1, 2, 3 or 4 (several are fine, e.g. 1 3).");
        }
    }

    public static bool AskOneCopy(bool current, TextReader input, TextWriter output)
    {
        output.WriteLine();
        output.WriteLine("Games you already have on Steam, or in more than one launcher:");
        output.WriteLine("  1. Sync only games I don't have on Steam (one copy of each game)");
        output.WriteLine("  2. Sync multiple copies from different launchers");
        string def = current ? "1" : "2";
        while (true)
        {
            output.Write($"Type 1 or 2, then press Enter [{def}]: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return current; }
            switch (line.Trim())
            {
                case "": return current;
                case "1": return true;
                case "2": return false;
            }
            output.WriteLine("Please type 1 or 2.");
        }
    }

    /// <summary>Asked once when "one copy" is picked without a key; Enter skips (and isn't asked again).</summary>
    public static string? AskSteamApiKey(TextReader input, TextWriter output)
    {
        output.WriteLine();
        output.WriteLine("Without a Steam Web API key the tool only knows the Steam games installed or played on this PC.");
        output.WriteLine("For your whole Steam library, get a free key at https://steamcommunity.com/dev/apikey (any domain name works)");
        output.Write("and paste it here, or press Enter to skip: ");
        var line = input.ReadLine()?.Trim();
        return string.IsNullOrEmpty(line) ? null : line;
    }

    /// <summary>"1 3", "1,3", "13" → Ubisoft + Epic; "4" anywhere → all. Null when it isn't a valid answer.</summary>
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
                case '4': result.UnionWith(SyncOptions.AllSources); break;
                case ' ' or ',' or ';' or '.' or '\t': break;
                default: return null;
            }
        }
        return result.Count > 0 ? result : null;
    }

    /// <summary>For --sources: "epic,ubisoft", "ea", "all".</summary>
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
        _ => null,
    };

    private static string Numbers(IReadOnlySet<GameSource> s) =>
        s.SetEquals(SyncOptions.AllSources) ? "4"
            : string.Join(" ", new[] { (GameSource.Ubisoft, "1"), (GameSource.EA, "2"), (GameSource.Epic, "3") }.Where(x => s.Contains(x.Item1)).Select(x => x.Item2));
}
