using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HeroicSteamSync.Emulation;

/// <summary>Library images of one game: portrait cover, wide header, hero banner, logo and icon (null when there's none).</summary>
public sealed record GameArt(string? Portrait, string? Wide, string? Hero, string? Logo, string? Icon)
{
    public bool Any => Portrait is not null || Wide is not null || Hero is not null || Logo is not null || Icon is not null;
}

/// <summary>
/// Artwork from SteamGridDB (https://www.steamgriddb.com), the community site Steam ROM Manager, BoilR and Heroic use
/// for games that aren't on Steam. Its API (v2) needs a free key, sent as "Authorization: Bearer &lt;key&gt;":
/// /search/autocomplete/&lt;title&gt; finds the game (an exact title match wins, otherwise the first answer), then
/// /grids (600x900 portrait; 460x215 or 920x430 wide), /heroes, /logos and /icons (PNG) give the images, static
/// ones only, without NSFW or humor images, best rated first. Answers are remembered in
/// %LOCALAPPDATA%\HeroicSteamSync\steamgriddb.json: games it doesn't know are asked again after 30 days, the
/// others after 90 days (or on --redownload-images).
/// </summary>
public sealed class SteamGridDb : IDisposable
{
    public const string ApiBase = "https://www.steamgriddb.com/api/v2";
    private static readonly TimeSpan RecheckMissing = TimeSpan.FromDays(30);
    private static readonly TimeSpan RecheckFound = TimeSpan.FromDays(90);
    private const string Filters = "types=static&nsfw=false&humor=false";

    private readonly HttpClient _http;
    private readonly string _cachePath;
    private readonly bool _refresh;
    private readonly object _lock = new();
    private readonly Dictionary<string, (int? Id, GameArt? Art, DateTime Checked)> _cache = new(StringComparer.Ordinal);
    private volatile bool _stopped;

    /// <summary>The key was refused (401/403): no more lookups this run.</summary>
    public bool KeyRejected { get; private set; }
    /// <summary>SteamGridDB asked to slow down (429): no more lookups this run; the next sync goes on.</summary>
    public bool RateLimited { get; private set; }

    public SteamGridDb(string apiKey, string stateDir, bool refresh = false, HttpMessageHandler? handler = null)
    {
        _cachePath = Path.Combine(stateDir, "steamgriddb.json");
        _refresh = refresh;
        _http = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        Load();
    }

    /// <summary>The game's images on SteamGridDB, or null when it has none (or couldn't be asked).</summary>
    public async Task<GameArt?> FindAsync(string title, CancellationToken ct)
    {
        string key = SteamStore.Normalize(title);
        if (key.Length == 0) return null;
        lock (_lock)
            if (!_refresh && _cache.TryGetValue(key, out var hit) &&
                DateTime.UtcNow - hit.Checked < (hit.Id is null ? RecheckMissing : RecheckFound))
                return hit.Art;
        if (_stopped) return null;

        var search = await GetAsync($"{ApiBase}/search/autocomplete/{Uri.EscapeDataString(title)}", ct);
        if (search is null) return null;
        int? id = PickGame(search, title);
        if (id is null)
        {
            lock (_lock) _cache[key] = (null, null, DateTime.UtcNow);
            return null;
        }

        var requests = new[]
        {
            $"{ApiBase}/grids/game/{id}?dimensions=600x900&{Filters}",
            $"{ApiBase}/grids/game/{id}?dimensions=460x215,920x430&{Filters}",
            $"{ApiBase}/heroes/game/{id}?{Filters}",
            $"{ApiBase}/logos/game/{id}?{Filters}",
            $"{ApiBase}/icons/game/{id}?mimes=image/png&{Filters}",
        };
        var urls = new string?[requests.Length];
        bool complete = true;
        for (int i = 0; i < requests.Length; i++)
        {
            var json = await GetAsync(requests[i], ct);
            if (json is null) { complete = false; continue; }
            urls[i] = FirstImage(json);
        }
        var art = new GameArt(urls[0], urls[1], urls[2], urls[3], urls[4]);
        if (complete) lock (_lock) _cache[key] = (id, art.Any ? art : null, DateTime.UtcNow);
        return art.Any ? art : null;
    }

    /// <summary>The game in an autocomplete answer: the one whose title matches exactly (letters and digits), else the first.</summary>
    internal static int? PickGame(string json, string title)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o || o["data"] is not JsonArray data) return null;
            string want = SteamStore.Normalize(title);
            int? first = null;
            foreach (var g in data)
            {
                if (g?["id"] is not JsonValue v || !v.TryGetValue<int>(out var id)) continue;
                first ??= id;
                if (SteamStore.Normalize((string?)g["name"] ?? "") == want) return id;
            }
            return first;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>The first image address in a grids/heroes/logos/icons answer. Addresses ending in "?" are images taken down.</summary>
    internal static string? FirstImage(string json)
    {
        try
        {
            if (JsonNode.Parse(json)?["data"] is not JsonArray data) return null;
            foreach (var img in data)
                if ((string?)img?["url"] is { Length: > 0 } url && !url.EndsWith('?') &&
                    Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp))
                    return url;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        return null;
    }

    private async Task<string?> GetAsync(string url, CancellationToken ct)
    {
        if (_stopped) return null;
        try
        {
            using var resp = await _http.GetAsync(url, ct);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) { KeyRejected = true; _stopped = true; return null; }
            if (resp.StatusCode == HttpStatusCode.TooManyRequests) { RateLimited = true; _stopped = true; return null; }
            if (resp.StatusCode == HttpStatusCode.NotFound) return "{\"success\":true,\"data\":[]}"; // an answer: nothing there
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
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)) continue;
                int? id = o["id"] is JsonValue jv && jv.TryGetValue<int>(out var x) ? x : null;
                var art = new GameArt((string?)o["portrait"], (string?)o["wide"], (string?)o["hero"], (string?)o["logo"], (string?)o["icon"]);
                _cache[key] = (id, art.Any ? art : null, at);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException) { }
    }

    public void Save()
    {
        var root = new JsonObject();
        lock (_lock)
            foreach (var (key, v) in _cache.OrderBy(k => k.Key, StringComparer.Ordinal))
                root[key] = new JsonObject
                {
                    ["id"] = v.Id,
                    ["portrait"] = v.Art?.Portrait,
                    ["wide"] = v.Art?.Wide,
                    ["hero"] = v.Art?.Hero,
                    ["logo"] = v.Art?.Logo,
                    ["icon"] = v.Art?.Icon,
                    ["checked"] = v.Checked.ToString("o", CultureInfo.InvariantCulture),
                };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            var tmp = _cachePath + ".tmp";
            File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _cachePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose() => _http.Dispose();
}
