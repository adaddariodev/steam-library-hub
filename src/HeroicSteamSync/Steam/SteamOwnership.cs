using System.Text;
using System.Text.Json;

namespace HeroicSteamSync.Steam;

/// <summary>
/// Which Steam games you have, for "sync only games I don't have on Steam".
/// <list type="bullet">
/// <item>With a Steam Web API key (https://steamcommunity.com/dev/apikey): your whole Steam library
/// (IPlayerService/GetOwnedGames), the only complete source.</item>
/// <item>Without one: what this PC knows, i.e. every game installed in a Steam library folder
/// (steamapps\libraryfolders.vdf) plus every game this account has started on this PC
/// (userdata\&lt;id&gt;\config\localconfig.vdf). Games you own but never installed or played here are missed.</item>
/// </list>
/// </summary>
public static class SteamOwnership
{
    private const long SteamId64Base = 76561197960265728;

    public sealed record Result(HashSet<uint> AppIds, bool Complete, string Description);

    public static async Task<Result> LoadAsync(SteamInstall steam, SteamUser user, string? apiKey,
        Func<string, CancellationToken, Task<string?>> httpGet, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(apiKey) && long.TryParse(user.AccountId, out var account))
        {
            var url = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/?key=" + Uri.EscapeDataString(apiKey.Trim()) +
                      $"&steamid={SteamId64Base + account}&include_played_free_games=1&include_free_sub=1&skip_unvetted_apps=0&format=json";
            var json = await httpGet(url, ct);
            if (json is not null && FromWebApi(json) is { } owned)
                return new Result(owned, true, $"your Steam library ({owned.Count} games, from the Steam Web API)");
            Console.Error.WriteLine("The Steam Web API did not answer with your games (wrong key, or Steam is down); using what this PC knows.");
        }

        var ids = new HashSet<uint>();
        try
        {
            var localConfig = Path.Combine(user.ConfigDir, "localconfig.vdf");
            if (File.Exists(localConfig)) ids.UnionWith(FromLocalConfig(File.ReadAllText(localConfig)));
            var folders = Path.Combine(steam.RootDir, "steamapps", "libraryfolders.vdf");
            if (File.Exists(folders)) ids.UnionWith(FromLibraryFolders(File.ReadAllText(folders)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not read Steam's game lists: {ex.Message}");
        }
        return new Result(ids, false, $"the {ids.Count} Steam games installed or played on this PC");
    }

    /// <summary>GetOwnedGames answer → app ids; null when it has no game list (private data, wrong key).</summary>
    internal static HashSet<uint>? FromWebApi(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("response", out var r) || !r.TryGetProperty("games", out var games) ||
                games.ValueKind != JsonValueKind.Array) return null;
            var ids = new HashSet<uint>();
            foreach (var g in games.EnumerateArray())
                if (g.TryGetProperty("appid", out var id) && id.TryGetUInt32(out var v)) ids.Add(v);
            return ids;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>App ids under UserLocalConfigStore/Software/Valve/Steam/apps.</summary>
    internal static IEnumerable<uint> FromLocalConfig(string text) =>
        IdsUnder(text, path => path.Count == 5 && Is(path[0], "UserLocalConfigStore") && Is(path[1], "Software") &&
                               Is(path[2], "Valve") && Is(path[3], "Steam") && Is(path[4], "apps"));

    /// <summary>App ids under libraryfolders/&lt;n&gt;/apps (every Steam library folder's installed games).</summary>
    internal static IEnumerable<uint> FromLibraryFolders(string text) =>
        IdsUnder(text, path => path.Count == 3 && Is(path[0], "libraryfolders") && Is(path[2], "apps"));

    private static bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Numeric keys (Steam app ids, below 2^31) directly inside the blocks the predicate selects.</summary>
    private static IEnumerable<uint> IdsUnder(string text, Func<List<string>, bool> isListBlock)
    {
        var result = new List<uint>();
        var path = new List<string>();
        string? pendingKey = null;
        foreach (var tok in Tokens(text))
        {
            if (tok == "{")
            {
                path.Add(pendingKey ?? "");
                pendingKey = null;
            }
            else if (tok == "}")
            {
                if (path.Count > 0) path.RemoveAt(path.Count - 1);
                pendingKey = null;
            }
            else if (pendingKey is null)
            {
                pendingKey = tok;
                if (isListBlock(path) && uint.TryParse(tok, out var id) && id is > 0 and < 0x80000000) result.Add(id);
            }
            else pendingKey = null; // "key" "value" pair done
        }
        return result;
    }

    /// <summary>Text VDF tokens: quoted strings (with \" and \\ escapes), bare words, braces; // comments and [$conditions] skipped.</summary>
    private static IEnumerable<string> Tokens(string s)
    {
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
            if (c is '{' or '}') { i++; yield return c.ToString(); continue; }
            if (c == '[') { while (i < s.Length && s[i] != ']') i++; i++; continue; }
            var sb = new StringBuilder();
            if (c == '"')
            {
                i++;
                while (i < s.Length && s[i] != '"')
                {
                    if (s[i] == '\\' && i + 1 < s.Length) { sb.Append(s[i + 1]); i += 2; continue; }
                    sb.Append(s[i++]);
                }
                i++;
            }
            else
                while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('{' or '}' or '"')) sb.Append(s[i++]);
            yield return sb.ToString();
        }
    }
}
