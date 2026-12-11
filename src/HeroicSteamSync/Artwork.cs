namespace HeroicSteamSync;

/// <summary>
/// Downloads Steam library images into userdata/&lt;id&gt;/config/grid, named the way Steam, BoilR and Heroic use:
/// &lt;id&gt;p (portrait), &lt;id&gt; (wide header), &lt;id&gt;_hero, &lt;id&gt;_logo. Existing files are never replaced,
/// so images you pick yourself in Steam are kept.
/// </summary>
public sealed class Artwork : IDisposable
{
    private static readonly string[] KnownExtensions = { ".png", ".jpg", ".jpeg", ".webp" };

    // 1x1 transparent PNG (same bytes as Heroic's transparentSteamLogoHex): hides the title text over the hero image.
    private static readonly byte[] TransparentPng = Convert.FromHexString(
        "89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000b494441541895636000020000050001d69f16cd0000000049454e44ae426082");

    private readonly HttpClient _http;
    private readonly string _gridDir;

    public Artwork(string gridDir)
    {
        _gridDir = gridDir;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("HeroicSteamSync/0.2");
    }

    public static bool Exists(string gridDir, string baseName) =>
        KnownExtensions.Any(ext => File.Exists(Path.Combine(gridDir, baseName + ext)));

    /// <summary>Returns the number of images written.</summary>
    public async Task<int> EnsureAsync(uint shortId, string? portrait, string? wide, string? logo, CancellationToken ct)
    {
        Directory.CreateDirectory(_gridDir);
        int written = 0;
        string id = shortId.ToString();
        written += await FetchAsync($"{id}p", portrait, ct);
        written += await FetchAsync(id, wide, ct);
        written += await FetchAsync($"{id}_hero", wide, ct);
        if (logo is not null) written += await FetchAsync($"{id}_logo", logo, ct);
        else if (!Exists(_gridDir, $"{id}_logo"))
        {
            await File.WriteAllBytesAsync(Path.Combine(_gridDir, $"{id}_logo.png"), TransparentPng, ct);
            written++;
        }
        return written;
    }

    private async Task<int> FetchAsync(string baseName, string? url, CancellationToken ct)
    {
        if (url is null || Exists(_gridDir, baseName)) return 0;
        try
        {
            var bytes = await _http.GetByteArrayAsync(url, ct);
            string ext = SniffExtension(bytes);
            if (ext.Length == 0) return 0;
            var target = Path.Combine(_gridDir, baseName + ext);
            var tmp = target + ".tmp";
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            File.Move(tmp, target, overwrite: true);
            return 1;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            Console.Error.WriteLine($"  ! image {baseName}: {ex.Message}");
            return 0;
        }
    }

    internal static string SniffExtension(byte[] b)
    {
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ".png";
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return ".webp";
        return ""; // not an image (error page etc.)
    }

    public void Dispose() => _http.Dispose();
}
