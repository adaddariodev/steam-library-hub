using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SteamLibraryHub.Library;

/// <summary>One thing you own in the EA app (an "offer"), as EA's catalog describes it.</summary>
public sealed record EaOffer(string OfferId, string Slug, string Title, string Type, string? ContentId, string? CoverUrl, string? WideUrl);

/// <summary>
/// The games you own in the EA app, without asking for your EA sign-in:
/// 1. the EA app writes the offers of your library to its own log (%LOCALAPPDATA%\Electronic Arts\EA Desktop\Logs) when
///    it loads it;
/// 2. EA's public catalog (the one the EA app uses) turns those offer ids into titles, types and content ids. Only the
///    offer ids are sent, no account details.
/// The log starts over when the EA app starts, so what was found is remembered per EA account in
/// %LOCALAPPDATA%\SteamLibraryHub\ea-library.json and added to.
/// </summary>
public sealed partial class EaOwned
{
    private const string CatalogUrl = "https://service-aggregation-layer.juno.ea.com/graphql?query=";
    private readonly string _statePath;

    public EaOwned(string stateDir) => _statePath = Path.Combine(stateDir, "ea-library.json");

    /// <summary>Your EA base games, one offer list per game, or null when the EA app's library was never seen.</summary>
    public List<List<EaOffer>>? Read(Func<string, CancellationToken, Task<string?>> httpGet)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Electronic Arts", "EA Desktop");
        var log = string.Concat(new[] { "EADesktop.log", "EADesktopVerbose.log" }.Select(f => ReadShared(Path.Combine(dir, "Logs", f))));
        return Read(AccountIn(dir), log, httpGet);
    }

    internal List<List<EaOffer>>? Read(string account, string log, Func<string, CancellationToken, Task<string?>> httpGet)
    {
        var known = Load(account);
        var missing = OffersInLog(log).Where(id => !known.ContainsKey(id)).OrderBy(id => id, StringComparer.Ordinal).ToList();
        bool complete = true, learned = false;
        foreach (var chunk in missing.Chunk(40))
        {
            var answer = httpGet(CatalogUrl + Uri.EscapeDataString(Query(chunk)), CancellationToken.None).GetAwaiter().GetResult();
            if (answer is null || ParseCatalog(answer) is not { } offers) { complete = false; continue; }
            foreach (var o in offers) { known[o.OfferId] = o; learned = true; }
        }
        if (!complete) Console.Error.WriteLine("EA's catalog did not answer: some EA games may be missing until the next sync.");
        if (learned) Save(account, known.Values);
        return known.Count == 0 ? null : BaseGames(known.Values);
    }

    /// <summary>The content ids of the base-game offers of this offer's game, in the order the sync uses (empty when unknown).</summary>
    public List<string> ContentIdsFor(string offerId)
    {
        foreach (var account in LoadRoot().Select(a => a.Key).ToList())
        {
            var offers = Load(account);
            if (offers.TryGetValue(offerId, out var offer))
                return BaseGames(offers.Values).FirstOrDefault(g => g[0].Slug == offer.Slug)?
                    .Select(o => o.ContentId).OfType<string>().Distinct(StringComparer.Ordinal).ToList() ?? new();
        }
        return new();
    }

    /// <summary>All content ids of the game this offer belongs to, from what the last sync remembered.</summary>
    public HashSet<string> ContentIdsOf(string offerId)
    {
        foreach (var account in LoadRoot().Select(a => a.Key).ToList())
        {
            var offers = Load(account);
            if (offers.TryGetValue(offerId, out var offer))
                return offers.Values.Where(o => o.Slug == offer.Slug).Select(o => o.ContentId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        }
        return new();
    }

    internal static List<List<EaOffer>> BaseGames(IEnumerable<EaOffer> offers) =>
        offers.Where(o => o.Type == "BASE_GAME").GroupBy(o => o.Slug)
            .Select(g => g.OrderBy(o => o.ContentId is null).ThenBy(o => o.OfferId, StringComparer.Ordinal).ToList()).ToList();

    /// <summary>
    /// Offers the EA app looked up in your library. It also looks up games you only viewed in its store; those it
    /// reports as "Found no offer id matching ... in entitlement list".
    /// </summary>
    internal static HashSet<string> OffersInLog(string log)
    {
        var owned = LicenseLine().Matches(log).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var notOwned = NotOwnedLine().Matches(log).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        owned.UnionWith(StatusLine().Matches(log).Select(m => m.Groups[1].Value).Where(id => !notOwned.Contains(id)));
        return owned;
    }

    private static string Query(IEnumerable<string> offerIds)
    {
        var ids = string.Join(",", offerIds.Select(id => $"\"{id}\"")); // ids only have letters, digits and . : - _ (see the patterns)
        return $"query{{legacyOffers(offerIds:[{ids}],locale:\"DEFAULT\"){{offerId:id contentId}} gameProducts(offerIds:[{ids}],locale:\"DEFAULT\")" +
               "{items{originOfferId gameSlug baseItem{title gameType packArt{largestImage{path}} keyArt{largestImage{path}}}}}}";
    }

    /// <summary>Null when it isn't a catalog answer. Offers EA no longer lists are left out.</summary>
    internal static List<EaOffer>? ParseCatalog(string json)
    {
        try
        {
            if (JsonNode.Parse(json)?["data"] is not JsonObject data || data["gameProducts"]?["items"] is not JsonArray items) return null;
            var contentIds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var o in (data["legacyOffers"] as JsonArray ?? new()).OfType<JsonObject>())
                if ((string?)o["offerId"] is { } id && (string?)o["contentId"] is { Length: > 0 } content) contentIds[id] = content;
            var offers = new List<EaOffer>();
            foreach (var p in items.OfType<JsonObject>())
                if ((string?)p["originOfferId"] is { } id && (string?)p["gameSlug"] is { } slug && p["baseItem"] is JsonObject item &&
                    ((string?)item["title"])?.Trim() is { Length: > 0 } title && (string?)item["gameType"] is { } type)
                    offers.Add(new EaOffer(id, slug, title, type, contentIds.GetValueOrDefault(id), Image(item["packArt"]), Image(item["keyArt"])));
            return offers;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }

        static string? Image(JsonNode? art) => (string?)art?["largestImage"]?["path"];
    }

    /// <summary>The EA account used last on this PC: the EA app keeps a user_&lt;id&gt;.ini for each.</summary>
    private static string AccountIn(string eaDir)
    {
        var dir = new DirectoryInfo(eaDir);
        var ini = dir.Exists ? dir.GetFiles("user_*.ini").MaxBy(f => f.LastWriteTimeUtc) : null;
        return ini is null ? "default" : Path.GetFileNameWithoutExtension(ini.Name);
    }

    private static string ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // the EA app may be open
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd() + "\n";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    // ------------------------------------------------------------------ remembered library

    private JsonObject LoadRoot()
    {
        try { return File.Exists(_statePath) && JsonNode.Parse(File.ReadAllText(_statePath)) is JsonObject root ? root : new(); }
        catch (Exception ex) when (ex is IOException or JsonException) { return new(); }
    }

    private Dictionary<string, EaOffer> Load(string account)
    {
        var offers = new Dictionary<string, EaOffer>(StringComparer.Ordinal);
        foreach (var (id, node) in LoadRoot()[account] as JsonObject ?? new())
            if (node is JsonObject o && (string?)o["slug"] is { } slug && (string?)o["title"] is { } title && (string?)o["type"] is { } type)
                offers[id] = new EaOffer(id, slug, title, type, (string?)o["contentId"], (string?)o["cover"], (string?)o["wide"]);
        return offers;
    }

    private void Save(string account, IEnumerable<EaOffer> offers)
    {
        var mine = new JsonObject();
        foreach (var o in offers.OrderBy(o => o.OfferId, StringComparer.Ordinal))
            mine[o.OfferId] = new JsonObject
            {
                ["title"] = o.Title, ["slug"] = o.Slug, ["type"] = o.Type,
                ["contentId"] = o.ContentId, ["cover"] = o.CoverUrl, ["wide"] = o.WideUrl,
            };
        var root = LoadRoot();
        root[account] = mine;
        Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
        var tmp = _statePath + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _statePath, overwrite: true);
    }

    [GeneratedRegex(@"requestLicenseRefresh\)[^\r\n]*?offerId=\[([\w.:-]+)\]")]
    private static partial Regex LicenseLine();
    [GeneratedRegex(@"getGameStatusV2\)\s+offerId=\[([\w.:-]+)\] slug=")]
    private static partial Regex StatusLine();
    [GeneratedRegex(@"getGameStatusV2\)\s+Found no offer id matching '([\w.:-]+)'")]
    private static partial Regex NotOwnedLine();
}
