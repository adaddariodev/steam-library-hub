using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HeroicSteamSync.Steam;

/// <summary>
/// Edits Steam collections in userdata/&lt;id&gt;/config/cloudstorage/cloud-storage-namespace-1.json
/// (the format Steam uses since late 2025). Based on BoilR's steam/collections.rs and Steam ROM Manager's
/// category-manager.ts. Each changed entry gets <c>version</c> = timestamp, as Steam ROM Manager does:
/// without it Steam kept our collection but emptied its game list (seen on a real library, Dec 2026).
/// Entries we don't change are written back exactly as they were.
/// </summary>
public sealed class Collections
{
    public const string KeyTag = "heroicsync";

    // Steam writes plain \" escapes; the default encoder would rewrite every quote as ".
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    private readonly JsonArray _all;
    private readonly long _now;
    public bool Changed { get; private set; }

    private Collections(JsonArray all, long now) { _all = all; _now = now; }

    /// <summary>Null when the file does not have the expected shape (then nothing must be written).</summary>
    public static Collections? Parse(string json, long nowUnix) =>
        JsonNode.Parse(json) is JsonArray all ? new Collections(all, nowUnix) : null;

    public string ToJson() => _all.ToJsonString(Json);

    public static string KeyFor(string name)
    {
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(name)).TrimEnd('=');
        return $"{KeyTag}-{b64}";
    }

    /// <summary>Creates or updates one of our own static collections so it lists exactly these games.</summary>
    public void SetOwnCollection(string name, IEnumerable<uint> gameIds)
    {
        string id = KeyFor(name);
        string fullKey = $"user-collections.{id}";
        var ids = gameIds.Distinct().OrderBy(x => x).ToList();

        int index = IndexOfKey(fullKey);
        if (index >= 0 && ReadValue(index) is { } current && current["is_deleted"] is null
            && Ids(current["added"]).SetEquals(ids) && Ids(current["removed"]).Count == 0
            && (string?)current["name"] == name && _all[index]![1]!["version"] is not null)
            return; // already right

        var value = new JsonObject
        {
            ["id"] = id,
            ["name"] = name,
            ["added"] = new JsonArray(ids.Select(x => (JsonNode)JsonValue.Create(x)).ToArray()),
            ["removed"] = new JsonArray(),
        };
        Put(index, fullKey, value);
    }

    /// <summary>
    /// For one of the user's own collections (found by its name, e.g. a dynamic "Installed" collection),
    /// keep the games in <paramref name="exclude"/> in its "removed" list and take the other
    /// <paramref name="managed"/> games out of it. Ids we don't manage are never touched.
    /// Returns false when no such collection exists.
    /// </summary>
    public bool SetExclusions(string collectionName, IEnumerable<uint> exclude, IEnumerable<uint> managed)
    {
        for (int i = 0; i < _all.Count; i++)
        {
            if (_all[i] is not JsonArray pair || pair.Count != 2) continue;
            string? key = (string?)pair[0];
            if (key is null || !key.StartsWith("user-collections.") || key.StartsWith($"user-collections.{KeyTag}-")) continue;
            if (ReadValue(i) is not { } value || (string?)value["name"] != collectionName) continue;

            var excludeSet = exclude.ToHashSet();
            var managedSet = managed.ToHashSet();
            var removedNow = ListOf(value["removed"]);
            var newRemoved = removedNow.Where(x => !managedSet.Contains(x) || excludeSet.Contains(x)).ToList();
            foreach (var x in excludeSet) if (!newRemoved.Contains(x)) newRemoved.Add(x);
            var addedNow = ListOf(value["added"]);
            var newAdded = addedNow.Where(x => !excludeSet.Contains(x)).ToList();

            if (newRemoved.SequenceEqual(removedNow) && newAdded.SequenceEqual(addedNow)) return true;
            value["removed"] = new JsonArray(newRemoved.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
            value["added"] = new JsonArray(newAdded.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
            Put(i, key, value);
            return true;
        }
        return false;
    }

    /// <summary>Names of the user's live (not deleted) collections, for messages.</summary>
    public IEnumerable<string> Names()
    {
        for (int i = 0; i < _all.Count; i++)
            if (ReadValue(i)?["name"] is JsonNode n) yield return (string)n!;
    }

    private void Put(int index, string fullKey, JsonObject value)
    {
        var entry = new JsonObject
        {
            ["key"] = fullKey,
            ["timestamp"] = _now,
            ["value"] = value.ToJsonString(Json),
            ["version"] = _now.ToString(),
            ["conflictResolutionMethod"] = "custom",
            ["strMethodId"] = "union-collections",
        };
        var pair = new JsonArray(JsonValue.Create(fullKey), entry);
        if (index >= 0) _all[index] = pair; else _all.Add((JsonNode)pair); // non-generic Add: trim-safe
        Changed = true;
    }

    private int IndexOfKey(string fullKey)
    {
        for (int i = 0; i < _all.Count; i++)
            if (_all[i] is JsonArray p && p.Count == 2 && (string?)p[0] == fullKey) return i;
        return -1;
    }

    private JsonObject? ReadValue(int index)
    {
        if (_all[index] is not JsonArray pair || pair.Count != 2 || pair[1] is not JsonObject entry) return null;
        if (entry["is_deleted"] is JsonValue d && d.TryGetValue<bool>(out var deleted) && deleted) return null;
        if (entry["value"] is not JsonValue v || !v.TryGetValue<string>(out var s)) return null;
        try { return JsonNode.Parse(s) as JsonObject; } catch (JsonException) { return null; }
    }

    private static List<uint> ListOf(JsonNode? array) =>
        array is JsonArray a ? a.Select(n => n is JsonValue v && v.TryGetValue<uint>(out var x) ? x : 0u).Where(x => x != 0).ToList() : new();

    private static HashSet<uint> Ids(JsonNode? array) => ListOf(array).ToHashSet();
}
