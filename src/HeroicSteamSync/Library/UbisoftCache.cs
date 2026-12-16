using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HeroicSteamSync.Library;

/// <summary>A game in your Ubisoft Connect library. InstallId is the id its registry entry uses (usually the same).</summary>
public sealed record UbisoftProduct(uint Id, uint InstallId, string Title, string? CoverUrl);

/// <summary>
/// The games you own on Ubisoft Connect, from the files it keeps in %LOCALAPPDATA%\Ubisoft Game Launcher\cache:
/// configuration\configurations.vdat (every product it knows) and ownership\&lt;account&gt;.vdat (the ones you own).
/// Both are protobuf, encrypted with AES-256-GCM under a key in ..\store that Windows (DPAPI) only opens for your own
/// Windows account. They are only read, on this PC; your sign-in files are not touched. File layout worked out by
/// Playnite's Ubisoft library and github.com/Jayconius/Playnite-Ubisoft-Connect-Importer.
/// </summary>
public static partial class UbisoftCache
{
    private const string AssetUrl = "https://ubistatic3-a.akamaihd.net/orbit/uplay_launcher_3_0/assets/";

    /// <summary>Your Ubisoft Connect games, or null when its files are missing or can't be read.</summary>
    public static List<UbisoftProduct>? ReadOwned()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ubisoft Game Launcher");
        var configurations = Path.Combine(root, "cache", "configuration", "configurations.vdat");
        var ownershipDir = new DirectoryInfo(Path.Combine(root, "cache", "ownership"));
        if (!File.Exists(configurations) || !ownershipDir.Exists) return null;
        // One file per Ubisoft account used on this PC: the newest belongs to the one signed in last.
        var ownership = ownershipDir.GetFiles("*.vdat").MaxBy(f => f.LastWriteTimeUtc);
        if (ownership is null) return null;
        try
        {
            byte[] Key(string id) => OperatingSystem.IsWindows() ? Unprotect(File.ReadAllBytes(Path.Combine(root, "store", id + ".bin"))) : throw new PlatformNotSupportedException();
            return Games(Decrypt(File.ReadAllBytes(configurations), Key), OwnedIds(Decrypt(File.ReadAllBytes(ownership.FullName), Key)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or CryptographicException)
        {
            Console.Error.WriteLine($"Could not read your Ubisoft Connect library: {ex.Message}");
            return null;
        }
    }

    // ------------------------------------------------------------------ content

    /// <summary>Product ids in a decrypted ownership file.</summary>
    internal static HashSet<uint> OwnedIds(byte[] ownership) =>
        Fields(ownership).Where(f => f is { Number: 1, Data: not null })
            .Select(p => Fields(p.Data!).FirstOrDefault(f => f.Number == 1 && f.Data is null)).OfType<Field>()
            .Select(f => (uint)f.Value).ToHashSet();

    /// <summary>
    /// The playable games among the products you own. Left out: DLC and unlocks (nothing to start) and games bought on
    /// Steam (Ubisoft lists them too, but Steam runs them and already has them).
    /// </summary>
    internal static List<UbisoftProduct> Games(byte[] configurations, IReadOnlySet<uint> owned)
    {
        var games = new List<UbisoftProduct>();
        foreach (var product in Fields(configurations).Where(f => f is { Number: 1, Data: not null }))
        {
            uint id = 0, installId = 0;
            string yaml = "";
            foreach (var f in Fields(product.Data!))
            {
                if (f is { Number: 1, Data: null }) id = (uint)f.Value;
                else if (f is { Number: 2, Data: null }) installId = (uint)f.Value;
                else if (f is { Number: 3, Data: not null }) yaml = Encoding.UTF8.GetString(f.Data).Replace("\r\n", "\n");
            }
            if (!owned.Contains(id) || !StartGame().IsMatch(yaml) || ThirdParty().IsMatch(yaml) || Unlock().IsMatch(yaml)) continue;
            if (Text(yaml, "name") is not { Length: > 0 } title) continue;
            var cover = Text(yaml, "thumb_image");
            games.Add(new UbisoftProduct(id, installId, title,
                cover is not null && ImageFile().IsMatch(cover) ? AssetUrl + cover : null));
        }
        return games;
    }

    /// <summary>A value under "root:"; when it is a placeholder such as "l1", its default (English) localization.</summary>
    private static string? Text(string yaml, string key)
    {
        var m = Regex.Match(yaml, $@"^  {key}:[ \t]*(.+)$", RegexOptions.Multiline);
        if (!m.Success) return null;
        var value = Unquote(m.Groups[1].Value);
        var defaults = DefaultTexts().Match(yaml);
        if (defaults.Success)
        {
            var l = Regex.Match(defaults.Groups[1].Value, $@"^    {Regex.Escape(value)}:[ \t]*(.+)$", RegexOptions.Multiline);
            if (l.Success) value = Unquote(l.Groups[1].Value);
        }
        return value;
    }

    private static string Unquote(string yamlValue)
    {
        var v = yamlValue.Trim();
        if (v.Length >= 2 && v[0] == '\'' && v[^1] == '\'') return v[1..^1].Replace("''", "'").Trim();
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"')
        {
            try { return ((string?)JsonNode.Parse(v) ?? "").Trim(); }
            catch (System.Text.Json.JsonException) { return v[1..^1].Trim(); }
        }
        return v;
    }

    [GeneratedRegex("^  start_game:", RegexOptions.Multiline)]
    private static partial Regex StartGame();
    [GeneratedRegex("^  third_party_platform:", RegexOptions.Multiline)]
    private static partial Regex ThirdParty();
    [GeneratedRegex("^  is_ulc:[ \\t]*(?:yes|true)", RegexOptions.Multiline)]
    private static partial Regex Unlock();
    [GeneratedRegex("^  default:[ \\t]*\\n((?:    .*(?:\\n|$))+)", RegexOptions.Multiline)]
    private static partial Regex DefaultTexts();
    [GeneratedRegex("^[\\w.-]+\\.(?:jpg|jpeg|png)$", RegexOptions.IgnoreCase)]
    private static partial Regex ImageFile();

    // ------------------------------------------------------------------ file format

    /// <summary>{1: {1: {1: version, 2: {1: algorithm, 2: key id, 3: nonce, 4: tag}}, 2: ciphertext}}</summary>
    internal static byte[] Decrypt(byte[] file, Func<string, byte[]> keyById)
    {
        static byte[] Bytes(byte[] message, int number) =>
            Fields(message).FirstOrDefault(f => f.Number == number && f.Data is not null)?.Data ?? throw Unknown();
        static ulong Number(byte[] message, int number) =>
            Fields(message).FirstOrDefault(f => f.Number == number && f.Data is null)?.Value ?? 0;

        var envelope = Bytes(file, 1);
        var header = Bytes(envelope, 1);
        var cipherText = Bytes(envelope, 2);
        var crypto = Bytes(header, 2);
        var keyId = Encoding.ASCII.GetString(Bytes(crypto, 2));
        var nonce = Bytes(crypto, 3);
        var tag = Bytes(crypto, 4);
        if (Number(header, 1) != 1 || Number(crypto, 1) != 1 || nonce.Length != 12 || tag.Length != 16 || !keyId.All(char.IsAsciiLetterOrDigit))
            throw Unknown();

        var key = keyById(keyId);
        if (key.Length != 32) throw Unknown();
        var plain = new byte[cipherText.Length];
        using var aes = new AesGcm(key, tag.Length);
        aes.Decrypt(nonce, cipherText, tag, plain);
        return plain;
    }

    private static InvalidDataException Unknown() => new("its files have a format this version doesn't know.");

    /// <summary>One protobuf field: a number (Data null) or bytes.</summary>
    internal sealed record Field(int Number, ulong Value, byte[]? Data);

    internal static List<Field> Fields(byte[] message)
    {
        var fields = new List<Field>();
        int pos = 0;
        ulong Varint()
        {
            ulong value = 0;
            for (int shift = 0; shift < 64 && pos < message.Length; shift += 7)
            {
                byte b = message[pos++];
                value |= (ulong)(b & 0x7f) << shift;
                if (b < 0x80) return value;
            }
            throw Unknown();
        }
        byte[] Take(ulong length)
        {
            if (length > (ulong)(message.Length - pos)) throw Unknown();
            var bytes = message[pos..(pos + (int)length)];
            pos += (int)length;
            return bytes;
        }
        while (pos < message.Length)
        {
            ulong tag = Varint();
            int number = (int)(tag >> 3);
            fields.Add((tag & 7) switch
            {
                0 => new Field(number, Varint(), null),
                1 => new Field(number, 0, Take(8)),
                2 => new Field(number, 0, Take(Varint())),
                5 => new Field(number, 0, Take(4)),
                _ => throw Unknown(),
            });
        }
        return fields;
    }

    // ------------------------------------------------------------------ Windows data protection

    [SupportedOSPlatform("windows")]
    private static unsafe byte[] Unprotect(byte[] data)
    {
        fixed (byte* p = data)
        {
            var input = new DataBlob { Size = data.Length, Data = (IntPtr)p };
            if (!CryptUnprotectData(in input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1 /* never show a prompt */, out var output))
                throw new CryptographicException("Windows could not open its key for this user.");
            try
            {
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally { LocalFree(output.Data); }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob { public int Size; public IntPtr Data; }

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(in DataBlob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr memory);
}
