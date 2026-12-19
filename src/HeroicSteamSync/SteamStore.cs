using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HeroicSteamSync;

/// <summary>
/// Finds the Steam Store app id of a game.
/// 1. Epic and GOG games: GOG's public GamesDB, which links store ids across platforms (the lookup Heroic uses):
///    https://gamesdb.gog.com/platforms/&lt;epic|gog&gt;/external_releases/&lt;Epic app name or GOG id&gt; → release with
///    platform_id "steam".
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

    /// <summary>
    /// The small square icon Steam shows next to each game in the library list, by app id: the icon hash comes from
    /// ICommunityService/GetApps (public, no key), asked 50 games at a time. Games Steam doesn't answer for are left out.
    /// </summary>
    public async Task<Dictionary<uint, string[]>> IconUrlsAsync(IEnumerable<uint> appIds, CancellationToken ct)
    {
        var result = new Dictionary<uint, string[]>();
        foreach (var chunk in appIds.Distinct().Order().Chunk(50))
        {
            var url = "https://api.steampowered.com/ICommunityService/GetApps/v1/?" +
                      string.Join("&", chunk.Select((id, i) => $"appids%5B{i}%5D={id}"));
            var json = await _get(url, ct);
            if (json is null) continue;
            foreach (var (id, hash) in IconHashes(json))
                result[id] = new[]
                {
                    $"https://shared.fastly.steamstatic.com/community_assets/images/apps/{id}/{hash}.jpg",
                    $"https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/{id}/{hash}.jpg",
                };
        }
        return result;
    }

    /// <summary>GetApps answer → (app id, icon hash) for every app that has an icon.</summary>
    internal static IEnumerable<(uint AppId, string Hash)> IconHashes(string json)
    {
        var list = new List<(uint, string)>();
        try
        {
            if (JsonNode.Parse(json)?["response"]?["apps"] is not JsonArray apps) return list;
            foreach (var a in apps)
                if (a?["appid"] is JsonValue v && v.TryGetValue<uint>(out var id) && (string?)a["icon"] is { Length: > 0 } hash &&
                    hash.All(char.IsAsciiHexDigit))
                    list.Add((id, hash));
        }
        catch (JsonException) { }
        return list;
    }

    /// <summary>The same HTTP GET the store lookups use (null = no answer), for other Steam requests.</summary>
    public Task<string?> Get(string url, CancellationToken ct) => _get(url, ct);

    /// <summary>The Steam app id of any library game: Epic and GOG games through GamesDB, then (all) by exact title.</summary>
    public Task<uint?> ResolveAsync(Library.LibraryGame game, CancellationToken ct) =>
        game.FromEpic ? ResolveAsync(game.Key, game.Title, ct)
        : game.Source == Library.GameSource.Gog ? ResolveAsync(("gog", game.Key), game.Id, game.Title, ct)
        : ResolveAsync(null, game.Id, game.Title, ct);

    public Task<uint?> ResolveAsync(string epicAppName, string title, CancellationToken ct) =>
        ResolveAsync(("epic", epicAppName), epicAppName, title, ct);

    /// <summary>GOG GamesDB's address for a game of another store ("epic" or "gog" and the game's id there).</summary>
    public static string GamesDbUrl(string platform, string externalId) =>
        $"https://gamesdb.gog.com/platforms/{platform}/external_releases/{Uri.EscapeDataString(externalId)}";

    private async Task<uint?> ResolveAsync((string Platform, string Id)? gamesDbRelease, string cacheKey, string title, CancellationToken ct)
    {
        lock (_lock)
            if (_cache.TryGetValue(cacheKey, out var hit) && (hit.AppId is not null || DateTime.UtcNow - hit.Checked < RecheckMissing))
                return hit.AppId;

        uint? found = null;
        bool answered = false;
        if (gamesDbRelease is { } release)
        {
            var gamesDb = await _get(GamesDbUrl(release.Platform, release.Id), ct);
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
/// "notes_shortcut_" + the shortcut name with ASCII punctuation and spaces replaced by "_" (see <see cref="FileName"/>).
/// Layout, as Steam's GameNotesCloudStore writes it:
/// {"notes":[{id, shortcut_name, ordinal, time_created, time_modified, title, content}], "shortcut_name": name};
/// content uses Steam's BBCode ([p], [url="..."]). Games found on Steam link to their store page, the others to
/// a Steam Store search for their title. The tool only adds or updates its own note
/// (id "heroicsync-steam-store"); your notes in the same file are kept as they are.
/// </summary>
public static partial class SteamNotes
{
    public const string NotesAppFolder = "2371090";
    public const string OurNoteId = "heroicsync-steam-store";

    /// <summary>
    /// Steam's own rule (GameNotesCloudStore in Steam's web code): the trimmed name, with every ASCII punctuation
    /// character and space except _ { | } ~ replaced by "_". Letters such as ™ or é are kept.
    /// </summary>
    public static string FileName(string shortcutName) => "notes_shortcut_" + SteamPunctuation().Replace(shortcutName.Trim(), "_");

    /// <summary>The name versions up to 0.7.1 used (every character but A-Z, a-z, 0-9 replaced), to clean up after them.</summary>
    public static string OldFileName(string shortcutName) => "notes_shortcut_" + NonAlnum().Replace(shortcutName.Trim(), "_");

    /// <summary>True when a notes file holds only the tool's own note, so it can be deleted.</summary>
    public static bool OnlyOurNote(string json)
    {
        try
        {
            return JsonNode.Parse(json)?["notes"] is JsonArray notes && notes.Count > 0 &&
                   notes.All(n => (string?)n?["id"] == OurNoteId);
        }
        catch (JsonException) { return false; }
    }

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
    public static Result Apply(string? existingJson, uint appId, long now, out string? json, string? shortcutName = null) =>
        Apply(existingJson, Content(appId), now, out json, shortcutName);

    /// <summary>
    /// Adds or updates our note with the given content (<see cref="Content"/> or <see cref="SearchContent"/>).
    /// <paramref name="shortcutName"/> is written as "shortcut_name" on the file and on our note, as Steam does.
    /// </summary>
    public static Result Apply(string? existingJson, string content, long now, out string? json, string? shortcutName = null)
    {
        json = null;
        shortcutName = shortcutName?.Trim();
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
        bool nameRight = shortcutName is null ||
                         ((string?)root["shortcut_name"] == shortcutName && (ours is null || (string?)ours["shortcut_name"] == shortcutName));
        if (ours is not null)
        {
            if ((string?)ours["content"] == content && nameRight) return Result.UpToDate;
            ours["title"] = "Steam Store";
            ours["content"] = content;
            ours["time_modified"] = now;
            if (shortcutName is not null) ours["shortcut_name"] = shortcutName;
        }
        else
        {
            var note = new JsonObject { ["id"] = OurNoteId };
            if (shortcutName is not null) note["shortcut_name"] = shortcutName;
            note["ordinal"] = notes.Count; // after the user's own notes
            notes.Add((JsonNode)note);
            note["time_created"] = now;
            note["time_modified"] = now;
            note["title"] = "Steam Store";
            note["content"] = content;
        }
        if (shortcutName is not null) root["shortcut_name"] = shortcutName;
        json = root.ToJsonString(new JsonSerializerOptions // compact, like Steam's own JSON.stringify
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        return Result.Write;
    }

    public enum Removal { NoteNotThere, DeleteFile, Rewrite }

    /// <summary>
    /// For the restore: the notes file without the tool's note. <see cref="Removal.DeleteFile"/> when the tool's note
    /// was the only one, <see cref="Removal.Rewrite"/> (with <paramref name="json"/>) when your own notes are kept.
    /// A file without the tool's note, or one in an unknown format, is left alone.
    /// </summary>
    public static Removal RemoveOurNote(string existingJson, out string? json)
    {
        json = null;
        JsonObject? root;
        try { root = JsonNode.Parse(existingJson) as JsonObject; }
        catch (JsonException) { return Removal.NoteNotThere; }
        if (root?["notes"] is not JsonArray notes) return Removal.NoteNotThere;
        var ours = notes.Where(n => (string?)n?["id"] == OurNoteId).ToList();
        if (ours.Count == 0) return Removal.NoteNotThere;
        if (ours.Count == notes.Count) return Removal.DeleteFile;
        foreach (var n in ours) notes.Remove(n);
        json = root.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return Removal.Rewrite;
    }

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NonAlnum();

    [GeneratedRegex("[!-/:-@ \\[\\\\\\]^`]")]
    private static partial Regex SteamPunctuation();
}
