using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SteamLibraryHub;

/// <summary>
/// Keeps Steam library images in userdata/&lt;id&gt;/config/grid up to date, named the way Steam, BoilR and Heroic
/// use: &lt;id&gt;p (portrait), &lt;id&gt; (wide header), &lt;id&gt;_hero, &lt;id&gt;_logo.
/// Every sync checks every image again: missing ones are downloaded, ones the tool wrote are replaced when the
/// source image changed (or always, with <c>forceDownload</c>). An image you replaced in Steam is recognised
/// because it no longer matches what the tool wrote, and is left alone.
/// </summary>
public sealed class Artwork : IDisposable
{
    private static readonly string[] KnownExtensions = { ".png", ".jpg", ".jpeg", ".webp" };
    /// <summary>The image slots of one game in grid: portrait, wide header, hero, logo and icon.</summary>
    public static readonly string[] SlotSuffixes = { "p", "", "_hero", "_logo", "_icon" };

    // 1x1 transparent PNG (same bytes as Heroic's transparentSteamLogoHex): hides the title text over the hero image.
    private static readonly byte[] TransparentPng = Convert.FromHexString(
        "89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000b494441541895636000020000050001d69f16cd0000000049454e44ae426082");
    private const string TransparentSource = "builtin:transparent-logo";

    private readonly HttpClient _http;
    private readonly string _gridDir;
    private readonly ArtworkState _state;
    private readonly bool _forceDownload;

    public Artwork(string gridDir, ArtworkState state, bool forceDownload = false, HttpMessageHandler? handler = null)
    {
        _gridDir = gridDir;
        _state = state;
        _forceDownload = forceDownload;
        _http = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        Directory.CreateDirectory(gridDir);
    }

    public static bool Exists(string gridDir, string baseName) => Find(gridDir, baseName) is not null;

    private static string? Find(string gridDir, string baseName) =>
        KnownExtensions.Select(ext => Path.Combine(gridDir, baseName + ext)).FirstOrDefault(File.Exists);

    /// <summary>
    /// <paramref name="otherPortrait"/>, <paramref name="otherWide"/> and <paramref name="otherHero"/> are used when the
    /// first address has no image (older games on Steam often have no library images).
    /// </summary>
    public async Task<ArtworkResult> RefreshAsync(uint shortId, string? portrait, string? wide, string? logo, CancellationToken ct,
        string? hero = null, string? otherPortrait = null, string? otherWide = null, string? otherHero = null)
    {
        var r = new ArtworkResult();
        string id = shortId.ToString();
        r.Add(await SlotAsync($"{id}p", ct, portrait, otherPortrait));
        r.Add(await SlotAsync(id, ct, wide, otherWide));
        r.Add(await SlotAsync($"{id}_hero", ct, hero, otherHero, otherWide, wide));
        r.Add(await SlotAsync($"{id}_logo", ct, logo, TransparentSource));
        return r;
    }

    /// <summary>The shortcut's icon, grid\&lt;id&gt;_icon.*: the outcome and the file's path (null when there is none).</summary>
    public async Task<(ArtworkOutcome Outcome, string? Path)> RefreshIconAsync(uint shortId, string[] candidates, CancellationToken ct)
    {
        string baseName = $"{shortId}_icon";
        var outcome = await SlotAsync(baseName, ct, candidates);
        return (outcome, Find(_gridDir, baseName));
    }

    private async Task<ArtworkOutcome> SlotAsync(string baseName, CancellationToken ct, params string?[] candidates)
    {
        var sources = candidates.OfType<string>().Distinct().ToList();
        if (sources.Count == 0) return ArtworkOutcome.NoSource;
        string? existing = Find(_gridDir, baseName);
        var record = _state.Get(baseName);

        if (existing is not null && record is not null)
        {
            string hash = Hash(await File.ReadAllBytesAsync(existing, ct));
            if (hash != record.Value.Hash) return ArtworkOutcome.KeptCustom;                          // replaced by you in Steam
            if (sources.Contains(record.Value.Source) && !_forceDownload) return ArtworkOutcome.Unchanged;   // already the current image
        }
        // Missing, written before the tool kept records (adopted and refreshed), source changed, or forced.

        byte[] bytes = Array.Empty<byte>();
        string source = "";
        for (int i = 0; i < sources.Count; i++)
        {
            source = sources[i];
            if (source == TransparentSource) { bytes = TransparentPng; break; }
            try { bytes = await _http.GetByteArrayAsync(source, ct); break; }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound && i + 1 < sources.Count) { } // try the next one
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                Console.Error.WriteLine($"  ! image {baseName}: {ex.Message}");
                return ArtworkOutcome.Failed;
            }
        }
        string ext = SniffExtension(bytes);
        if (ext.Length == 0) { Console.Error.WriteLine($"  ! image {baseName}: not an image"); return ArtworkOutcome.Failed; }

        var target = Path.Combine(_gridDir, baseName + ext);
        var tmp = target + ".tmp";
        await File.WriteAllBytesAsync(tmp, bytes, ct);
        File.Move(tmp, target, overwrite: true);
        if (existing is not null && !string.Equals(existing, target, StringComparison.OrdinalIgnoreCase))
            File.Delete(existing); // same image slot, other file type: don't leave two
        _state.Set(baseName, Hash(bytes), source);
        return ArtworkOutcome.Written;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static string SniffExtension(byte[] b)
    {
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ".png";
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return ".webp";
        return ""; // not an image (error page etc.)
    }

    public void Dispose() => _http.Dispose();
}

public enum ArtworkOutcome { Written, Unchanged, KeptCustom, Failed, NoSource }

public sealed class ArtworkResult
{
    public int Written { get; private set; }
    public int Unchanged { get; private set; }
    public int KeptCustom { get; private set; }
    public int Failed { get; private set; }

    public void Add(ArtworkOutcome outcome)
    {
        switch (outcome)
        {
            case ArtworkOutcome.Written: Written++; break;
            case ArtworkOutcome.Unchanged: Unchanged++; break;
            case ArtworkOutcome.KeptCustom: KeptCustom++; break;
            case ArtworkOutcome.Failed: Failed++; break;
        }
    }

    public void Add(ArtworkResult other)
    {
        Written += other.Written; Unchanged += other.Unchanged; KeptCustom += other.KeptCustom; Failed += other.Failed;
    }
}

/// <summary>
/// Remembers, per Steam user, which image the tool wrote into each grid slot (hash + source), in
/// %LOCALAPPDATA%\SteamLibraryHub\artwork-&lt;accountId&gt;.json.
/// </summary>
public sealed class ArtworkState
{
    private readonly string _path;
    private readonly Dictionary<string, (string Hash, string Source)> _slots;
    private readonly object _lock = new();

    private ArtworkState(string path, Dictionary<string, (string, string)> slots) { _path = path; _slots = slots; }

    public static ArtworkState Load(string stateDir, string accountId)
    {
        var path = Path.Combine(stateDir, $"artwork-{accountId}.json");
        var slots = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        try
        {
            if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject root)
                foreach (var (key, value) in root)
                    if (value?["hash"]?.GetValue<string>() is string h && value["source"]?.GetValue<string>() is string s)
                        slots[key] = (h, s);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Image records unreadable ({ex.Message}); images will be checked as on a first sync.");
        }
        return new ArtworkState(path, slots);
    }

    public (string Hash, string Source)? Get(string slot)
    {
        lock (_lock) return _slots.TryGetValue(slot, out var v) ? v : null;
    }

    public void Set(string slot, string hash, string source)
    {
        lock (_lock) _slots[slot] = (hash, source);
    }

    /// <summary>The shortcut ids the tool has written images for (the number at the start of each slot name).</summary>
    public HashSet<uint> ShortcutIds()
    {
        var ids = new HashSet<uint>();
        lock (_lock)
            foreach (var slot in _slots.Keys)
                if (uint.TryParse(new string(slot.TakeWhile(char.IsAsciiDigit).ToArray()), out var id) && id != 0) ids.Add(id);
        return ids;
    }

    /// <summary>When a shortcut's id changes, its images are renamed; their records follow.</summary>
    public void Rename(IEnumerable<(uint From, uint To)> renames)
    {
        lock (_lock)
            foreach (var (from, to) in renames)
                foreach (var suffix in Artwork.SlotSuffixes)
                    if (_slots.Remove($"{from}{suffix}", out var v)) _slots[$"{to}{suffix}"] = v;
    }

    /// <summary>These shortcuts were removed with their images: their records go too.</summary>
    public void Forget(IEnumerable<uint> ids)
    {
        lock (_lock)
            foreach (var id in ids)
                foreach (var suffix in Artwork.SlotSuffixes) _slots.Remove($"{id}{suffix}");
    }

    public void Save()
    {
        var root = new JsonObject();
        lock (_lock)
            foreach (var (key, v) in _slots.OrderBy(k => k.Key, StringComparer.Ordinal))
                root[key] = new JsonObject { ["hash"] = v.Hash, ["source"] = v.Source };
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _path, overwrite: true);
    }
}
