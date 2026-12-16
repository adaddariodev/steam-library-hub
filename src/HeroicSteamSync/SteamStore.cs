using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HeroicSteamSync;

/// <summary>
/// Finds the Steam Store app id of an Epic game.
/// 1. GOG's public GamesDB, which links store ids across platforms (the lookup Heroic uses):
///    https://gamesdb.gog.com/platforms/epic/external_releases/&lt;Epic app name&gt; → release with platform_id "steam".
/// 2. Fallback: Steam Store search by title, accepted only on an exact (normalised) title match.
/// Results are remembered in %LOCALAPPDATA%\HeroicSteamSync\steam-appids.json; "no Steam version" is checked again
/// after 30 days.
/// </summary>
public sealed partial class SteamStore : IDisposable
{
    private static readonly TimeSpan RecheckMissing = TimeSpan.FromDays(30);
    private readonly string _cachePath;
    private readonly Dictionary<string, (uint? AppId, DateTime Checked)> _cache = new(StringComparer.Ordinal);
    private readonly HttpClient _http;
    private readonly Func<string, CancellationToken, Task<string?>> _get;
    private readonly object _lock = new();

    public SteamStore(string stateDir, Func<string, CancellationToken, Task<string?>>? httpGet = null)
    {
        _cachePath = Path.Combine(stateDir, "steam-appids.json");
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        _get = httpGet ?? GetAsync;
        Load();
    }

    public static string StoreUrl(uint appId) => $"https://store.steampowered.com/app/{appId}/";

    /// <summary>The Steam Store search for a title, for games whose Steam page wasn't found.</summary>
    public static string SearchUrl(string title) => $"https://store.steampowered.com/search/?term={Uri.EscapeDataString(title.Trim())}";

    /// <summary>Steam's library images of a Steam game, for games whose launcher gives none (Ubisoft Connect, EA app).</summary>
    public static (string Portrait, string Wide, string Hero, string Logo) LibraryImages(uint appId)
    {
        string b = $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/";
        return (b + "library_600x900.jpg", b + "header.jpg", b + "library_hero.jpg", b + "logo.png");
    }

    /// <summary>The same HTTP GET the store lookups use (null = no answer), for other Steam requests.</summary>
    public Task<string?> Get(string url, CancellationToken ct) => _get(url, ct);

    /// <summary>The Steam app id of any library game: Epic games through GamesDB, then (all) by exact title.</summary>
    public Task<uint?> ResolveAsync(Library.LibraryGame game, CancellationToken ct) =>
        game.FromEpic ? ResolveAsync(game.Key, game.Title, ct) : ResolveAsync(null, game.Id, game.Title, ct);

    public Task<uint?> ResolveAsync(string epicAppName, string title, CancellationToken ct) =>
        ResolveAsync(epicAppName, epicAppName, title, ct);

    private async Task<uint?> ResolveAsync(string? epicAppName, string cacheKey, string title, CancellationToken ct)
    {
        lock (_lock)
            if (_cache.TryGetValue(cacheKey, out var hit) && (hit.AppId is not null || DateTime.UtcNow - hit.Checked < RecheckMissing))
                return hit.AppId;

        uint? found = null;
        bool answered = false;
        if (epicAppName is not null)
        {
            var gamesDb = await _get($"https://gamesdb.gog.com/platforms/epic/external_releases/{Uri.EscapeDataString(epicAppName)}", ct);
            if (gamesDb is not null) { answered = true; found = FromGamesDb(gamesDb); }
        }
        if (found is null)
        {
            var search = await _get($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(title)}&l=english&cc=US", ct);
            if (search is not null) { answered = true; found = FromStoreSearch(search, title); }
        }
        if (answered) // don't remember "not found" when both services were unreachable
            lock (_lock) _cache[cacheKey] = (found, DateTime.UtcNow);
        return found;
    }

    internal static uint? FromGamesDb(string json)
    {
        try
        {
            if (JsonNode.Parse(json)?["game"]?["releases"] is not JsonArray releases) return null;
            foreach (var r in releases)
                if ((string?)r?["platform_id"] == "steam" && uint.TryParse((string?)r?["external_id"], out var id)) return id;
        }
        catch (JsonException) { }
        return null;
    }

    internal static uint? FromStoreSearch(string json, string title)
    {
        try
        {
            if (JsonNode.Parse(json)?["items"] is not JsonArray items) return null;
            string want = Normalize(title);
            foreach (var item in items)
                if ((string?)item?["type"] == "app" && Normalize((string?)item?["name"] ?? "") == want &&
                    item?["id"] is JsonValue v && v.TryGetValue<uint>(out var id)) return id;
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>Lower case, accents and ™®© dropped, only letters and digits kept.</summary>
    internal static string Normalize(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private async Task<string?> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(url, ct);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return "{}"; // an answer: "not known"
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return null; }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_cachePath) || JsonNode.Parse(File.ReadAllText(_cachePath)) is not JsonObject root) return;
            foreach (var (key, v) in root)
            {
                if (v is not JsonObject o || !DateTime.TryParse((string?)o["checked"], CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var checkedAt)) continue;
                uint? id = o["steam"] is JsonValue jv && jv.TryGetValue<uint>(out var x) ? x : null;
                _cache[key] = (id, checkedAt);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }

    public void Save()
    {
        var root = new JsonObject();
        lock (_lock)
            foreach (var (key, v) in _cache.OrderBy(k => k.Key, StringComparer.Ordinal))
                root[key] = new JsonObject
                {
                    ["steam"] = v.AppId is uint id ? JsonValue.Create(id) : null,
                    ["checked"] = v.Checked.ToString("o", CultureInfo.InvariantCulture),
                };
        Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
        var tmp = _cachePath + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _cachePath, overwrite: true);
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>
/// Steam Notes for non-Steam games: one JSON file per shortcut in userdata\&lt;id&gt;\2371090\remote\, named
/// "notes_shortcut_" + the shortcut name with every character other than A-Z, a-z, 0-9 replaced by "_"
/// (the naming NSGTT uses). Layout {"notes":[{id, ordinal, time_created, time_modified, title, content}]};
/// content uses Steam's BBCode ([p], [url="..."]). Games found on Steam link to their store page, the others to
/// a Steam Store search for their title. The tool only adds or updates its own note
/// (id "heroicsync-steam-store"); your notes in the same file are kept as they are.
/// </summary>
public static partial class SteamNotes
{
    public const string NotesAppFolder = "2371090";
    public const string OurNoteId = "heroicsync-steam-store";

    public static string FileName(string shortcutName) => "notes_shortcut_" + NonAlnum().Replace(shortcutName.Trim(), "_");

    public static string Content(uint appId) =>
        $"[p]Steam Store: [url=\"{SteamStore.StoreUrl(appId)}\"]{SteamStore.StoreUrl(appId)}[/url][/p]";

    /// <summary>The note for a game whose Steam page wasn't found: a link to the Steam Store search for its title.</summary>
    public static string SearchContent(string title) =>
        $"[p]Steam Store search: [url=\"{SteamStore.SearchUrl(title)}\"]{SteamStore.SearchUrl(title)}[/url][/p]";

    public enum Result { Write, UpToDate, Unreadable }

    /// <summary>
    /// Adds or updates our note in a notes file's content. <paramref name="json"/> is the new content when the
    /// result is <see cref="Result.Write"/>. An existing file we don't understand is never touched.
    /// </summary>
    public static Result Apply(string? existingJson, uint appId, long now, out string? json) =>
        Apply(existingJson, Content(appId), now, out json);

    /// <summary>Adds or updates our note with the given content (<see cref="Content"/> or <see cref="SearchContent"/>).</summary>
    public static Result Apply(string? existingJson, string content, long now, out string? json)
    {
        json = null;
        JsonObject root;
        if (string.IsNullOrWhiteSpace(existingJson)) root = new JsonObject { ["notes"] = new JsonArray() };
        else
        {
            try { root = JsonNode.Parse(existingJson) as JsonObject ?? throw new JsonException(); }
            catch (JsonException) { return Result.Unreadable; }
            if (root["notes"] is not JsonArray) return Result.Unreadable;
        }
        var notes = (JsonArray)root["notes"]!;

        var ours = notes.OfType<JsonObject>().FirstOrDefault(n => (string?)n["id"] == OurNoteId);
        if (ours is not null)
        {
            if ((string?)ours["content"] == content) return Result.UpToDate;
            ours["title"] = "Steam Store";
            ours["content"] = content;
            ours["time_modified"] = now;
        }
        else
        {
            notes.Add((JsonNode)new JsonObject
            {
                ["id"] = OurNoteId,
                ["ordinal"] = notes.Count,
                ["time_created"] = now,
                ["time_modified"] = now,
                ["title"] = "Steam Store",
                ["content"] = content,
            });
        }
        json = root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        return Result.Write;
    }

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NonAlnum();
}
