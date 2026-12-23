using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteamLibraryHub.Steam;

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
    /// Creates or updates one of our own dynamic collections: no filter (every game in the library), minus the games in
    /// <paramref name="removed"/>, Steam's own "remove from this collection" list. Steam keeps it up to date by itself
    /// for Steam games bought later; the removed list is refreshed on every sync.
    /// </summary>
    /// <summary>Steam's app type for games, as its library filter stores it.</summary>
    const uint AppTypeGames = 1;

    public void SetOwnDynamicCollection(string name, IEnumerable<uint> removed)
    {
        string id = KeyFor(name);
        string fullKey = $"user-collections.{id}";
        var ids = removed.Distinct().OrderBy(x => x).ToList();

        int index = IndexOfKey(fullKey);
        if (index >= 0 && ReadValue(index) is { } current && current["filterSpec"] is JsonObject spec
            && Ids(spec["filterGroups"]?[0]?["rgOptions"]).SetEquals(new uint[] { AppTypeGames })
            && Ids(current["removed"]).SetEquals(ids) && Ids(current["added"]).Count == 0
            && (string?)current["name"] == name && _all[index]![1]!["version"] is not null)
            return; // already right

        // Steam skips a dynamic collection whose filter is empty: it lists nothing, not everything. So the first
        // group (the app type) asks for games, the way Steam's own "Games" filter does; the other eight stay empty.
        var groups = new JsonArray();
        for (int g = 0; g < 9; g++) // the nine filter groups Steam writes; the first one accepts a union
            groups.Add((JsonNode)new JsonObject
            {
                ["rgOptions"] = g == 0 ? new JsonArray(JsonValue.Create(AppTypeGames)) : new JsonArray(),
                ["bAcceptUnion"] = g == 0,
            });
        var value = new JsonObject
        {
            ["id"] = id,
            ["name"] = name,
            ["added"] = new JsonArray(),
            ["removed"] = new JsonArray(ids.Select(x => (JsonNode)JsonValue.Create(x)).ToArray()),
            ["filterSpec"] = new JsonObject
            {
                ["nFormatVersion"] = 2,
                ["strSearchText"] = "",
                ["filterGroups"] = groups,
                ["setSuggestions"] = new JsonObject(),
            },
        };
        Put(index, fullKey, value);
    }

    /// <summary>
    /// Puts these games in the collection called <paramref name="name"/>. If you already have a normal (not dynamic)
    /// collection with that name, they are added to it and nothing in it is removed; otherwise the tool keeps its own,
    /// which lists exactly these games. No empty collection is created.
    /// </summary>
    public void FillCollection(string name, IEnumerable<uint> gameIds)
    {
        var ids = gameIds.Distinct().ToList();
        for (int i = 0; i < _all.Count; i++)
        {
            if (_all[i] is not JsonArray pair || pair.Count != 2 || (string?)pair[0] is not { } key) continue;
            if (!key.StartsWith("user-collections.") || key.StartsWith($"user-collections.{KeyTag}-")) continue;
            if (ReadValue(i) is not { } value || value["filterSpec"] is not null) continue;
            if (!string.Equals((string?)value["name"], name, StringComparison.OrdinalIgnoreCase)) continue;
            var added = ListOf(value["added"]);
            var missing = ids.Except(added).ToList();
            if (missing.Count == 0) return;
            value["added"] = new JsonArray(added.Concat(missing).Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
            value["removed"] = new JsonArray(ListOf(value["removed"]).Except(missing).Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
            UpdateValue(i, value);
            return;
        }
        int own = IndexOfKey($"user-collections.{KeyFor(name)}");
        if (ids.Count > 0 || (own >= 0 && ReadValue(own) is not null)) SetOwnCollection(name, ids);
    }

    /// <summary>
    /// Removes one of our own collections (e.g. one an older version created), the way Steam records a deleted
    /// collection: the entry becomes {key, timestamp, is_deleted: true, version}. No-op when it doesn't exist.
    /// </summary>
    public void DeleteOwnCollection(string name)
    {
        string fullKey = $"user-collections.{KeyFor(name)}";
        int index = IndexOfKey(fullKey);
        if (index < 0 || ReadValue(index) is null) return; // absent or already deleted
        MarkDeleted(index, fullKey);
    }

    /// <summary>
    /// For the restore: deletes every collection the tool made, whatever its name or the version that made it, and
    /// every library shelf ("showcase") that shows one of them, the way Steam records a deletion. Returns the names
    /// of the deleted collections.
    /// </summary>
    public List<string> DeleteAllOwn()
    {
        var names = new List<string>();
        for (int i = 0; i < _all.Count; i++)
        {
            if ((string?)(_all[i] as JsonArray)?[0] is not { } key || ReadValue(i) is not { } value) continue;
            if (key.StartsWith($"user-collections.{KeyTag}-", StringComparison.Ordinal))
            {
                names.Add((string?)value["name"] ?? key);
                MarkDeleted(i, key);
            }
            else if (key.StartsWith("showcases.", StringComparison.Ordinal) &&
                     ((string?)value["strCollectionId"])?.StartsWith($"{KeyTag}-", StringComparison.Ordinal) == true)
                MarkDeleted(i, key);
        }
        return names;
    }

    /// <summary>
    /// When one launcher's games are removed: takes them out of the tool's own collections. Its normal collections named
    /// in <paramref name="delete"/>, and those left without a game, are deleted together with the shelves that show them.
    /// Returns the names of the deleted collections.
    /// </summary>
    public List<string> RemoveFromOwn(IReadOnlySet<uint> ids, IReadOnlySet<string> delete)
    {
        var names = new List<string>();
        var deletedIds = new HashSet<string>(StringComparer.Ordinal);
        const string Prefix = "user-collections.";
        for (int i = 0; i < _all.Count; i++)
        {
            if ((string?)(_all[i] as JsonArray)?[0] is not { } key || !key.StartsWith($"{Prefix}{KeyTag}-", StringComparison.Ordinal) ||
                ReadValue(i) is not { } value) continue;
            var name = (string?)value["name"] ?? key;
            bool dynamic = value["filterSpec"] is not null;
            List<uint> added = ListOf(value["added"]), removed = ListOf(value["removed"]);
            bool lists = added.Any(ids.Contains) || removed.Any(ids.Contains);
            if (!dynamic && (delete.Contains(name) || (lists && added.All(ids.Contains))))
            {
                names.Add(name);
                deletedIds.Add(key[Prefix.Length..]);
                MarkDeleted(i, key);
            }
            else if (lists)
            {
                value["added"] = new JsonArray(added.Where(x => !ids.Contains(x)).Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
                value["removed"] = new JsonArray(removed.Where(x => !ids.Contains(x)).Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
                UpdateValue(i, value);
            }
        }
        for (int i = 0; i < _all.Count; i++)
            if ((string?)(_all[i] as JsonArray)?[0] is { } key && key.StartsWith("showcases.", StringComparison.Ordinal) &&
                (string?)ReadValue(i)?["strCollectionId"] is { } shown && deletedIds.Contains(shown))
                MarkDeleted(i, key);
        return names;
    }

    /// <summary>The games listed in the tool's own normal (not dynamic) collections.</summary>
    public HashSet<uint> OwnCollectionGames()
    {
        var ids = new HashSet<uint>();
        for (int i = 0; i < _all.Count; i++)
            if ((string?)(_all[i] as JsonArray)?[0] is { } key && key.StartsWith($"user-collections.{KeyTag}-", StringComparison.Ordinal) &&
                ReadValue(i) is { } value && value["filterSpec"] is null)
                ids.UnionWith(ListOf(value["added"]));
        return ids;
    }

    /// <summary>
    /// For the restore: takes these games out of every collection of yours (Favorites and Hidden included), from
    /// both its game list ("added") and its "remove from this collection" list ("removed"). Everything else in each
    /// collection stays as it is, and collections without these games aren't rewritten. Returns the names of the
    /// changed collections.
    /// </summary>
    public List<string> ForgetGames(IReadOnlySet<uint> ids)
    {
        var names = new List<string>();
        if (ids.Count == 0) return names;
        bool Ours(JsonNode? n) => n is JsonValue v && v.TryGetValue<uint>(out var x) && ids.Contains(x);
        for (int i = 0; i < _all.Count; i++)
        {
            if ((string?)(_all[i] as JsonArray)?[0] is not { } key || !key.StartsWith("user-collections.", StringComparison.Ordinal) ||
                key.StartsWith($"user-collections.{KeyTag}-", StringComparison.Ordinal)) continue;
            if (ReadValue(i) is not { } value) continue;
            bool changed = false;
            foreach (var list in new[] { "added", "removed" })
            {
                if (value[list] is not JsonArray a || !a.Any(Ours)) continue;
                value[list] = new JsonArray(a.Where(n => !Ours(n)).Select(n => n?.DeepClone()).ToArray());
                changed = true;
            }
            if (!changed) continue;
            UpdateValue(i, value);
            names.Add((string?)value["name"] ?? key);
        }
        return names;
    }

    /// <summary>
    /// A shortcut's id follows from its program and name. When either changes, every collection that lists the game,
    /// yours included (Favorites, Hidden, ...), gets the new id in the old one's place.
    /// </summary>
    public void RenameGames(IReadOnlyDictionary<uint, uint> newIds)
    {
        if (newIds.Count == 0) return;
        uint? NewId(JsonNode? n) => n is JsonValue v && v.TryGetValue<uint>(out var x) && newIds.TryGetValue(x, out var to) ? to : null;
        for (int i = 0; i < _all.Count; i++)
        {
            if ((string?)(_all[i] as JsonArray)?[0] is not { } key || !key.StartsWith("user-collections.", StringComparison.Ordinal)) continue;
            if (ReadValue(i) is not { } value) continue;
            bool changed = false;
            foreach (var list in new[] { "added", "removed" })
            {
                if (value[list] is not JsonArray a || !a.Any(n => NewId(n) is not null)) continue;
                var seen = new HashSet<uint>();
                var renamed = new List<JsonNode?>();
                foreach (var n in a)
                {
                    var node = NewId(n) is { } to ? JsonValue.Create(to) : n?.DeepClone();
                    if (node is JsonValue v && v.TryGetValue<uint>(out var id) && !seen.Add(id)) continue; // listed twice
                    renamed.Add(node);
                }
                value[list] = new JsonArray(renamed.ToArray());
                changed = true;
            }
            if (changed) UpdateValue(i, value);
        }
    }

    private void MarkDeleted(int index, string fullKey)
    {
        var entry = new JsonObject
        {
            ["key"] = fullKey,
            ["timestamp"] = _now,
            ["is_deleted"] = true,
            ["version"] = _now.ToString(),
        };
        _all[index] = new JsonArray(JsonValue.Create(fullKey), entry);
        Changed = true;
    }

    /// <summary>
    /// For the user's own collections called <paramref name="collectionName"/> (case-insensitive; with
    /// <paramref name="dynamicOnly"/>, only dynamic ones, i.e. collections with a filter such as "installed"):
    /// keep the games in <paramref name="exclude"/> in the collection's "removed" list - Steam's own
    /// "remove from this collection" - and take the other <paramref name="managed"/> games out of it, so they
    /// show up again. Ids we don't manage are never touched. Returns how many collections matched.
    /// </summary>
    public int SetExclusions(string collectionName, IEnumerable<uint> exclude, IEnumerable<uint> managed, bool dynamicOnly = false)
    {
        var excludeSet = exclude.ToHashSet();
        var managedSet = managed.ToHashSet();
        int matched = 0;
        for (int i = 0; i < _all.Count; i++)
        {
            if (_all[i] is not JsonArray pair || pair.Count != 2) continue;
            string? key = (string?)pair[0];
            if (key is null || !key.StartsWith("user-collections.") || key.StartsWith($"user-collections.{KeyTag}-")) continue;
            if (ReadValue(i) is not { } value) continue;
            if (!string.Equals((string?)value["name"], collectionName, StringComparison.OrdinalIgnoreCase)) continue;
            if (dynamicOnly && value["filterSpec"] is null) continue;
            matched++;

            var removedNow = ListOf(value["removed"]);
            var newRemoved = removedNow.Where(x => !managedSet.Contains(x) || excludeSet.Contains(x)).ToList();
            foreach (var x in excludeSet) if (!newRemoved.Contains(x)) newRemoved.Add(x);
            var addedNow = ListOf(value["added"]);
            var newAdded = addedNow.Where(x => !excludeSet.Contains(x)).ToList();

            if (newRemoved.SequenceEqual(removedNow) && newAdded.SequenceEqual(addedNow)) continue;
            value["removed"] = new JsonArray(newRemoved.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
            value["added"] = new JsonArray(newAdded.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
            UpdateValue(i, value);
        }
        return matched;
    }

    /// <summary>Rewrites an existing entry of the user's: only value, timestamp and version change; its other fields stay.</summary>
    private void UpdateValue(int index, JsonObject value)
    {
        var entry = (JsonObject)((JsonArray)_all[index]!)[1]!;
        entry["timestamp"] = _now;
        entry["value"] = value.ToJsonString(Json);
        entry["version"] = _now.ToString();
        Changed = true;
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
