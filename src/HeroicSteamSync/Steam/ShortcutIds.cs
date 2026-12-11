using System.Text;

namespace HeroicSteamSync.Steam;

/// <summary>
/// Steam's id scheme for non-Steam shortcuts, as used by Steam ROM Manager, BoilR and Heroic:
/// top = crc32(Exe + AppName) | 0x80000000. The Exe string is used exactly as stored, quotes included.
/// </summary>
public static class ShortcutIds
{
    /// <summary>Unsigned 32-bit id; names the grid images ("&lt;id&gt;p.jpg") and is what collections list.</summary>
    public static uint ShortId(string exe, string appName) =>
        Crc32.Compute(Encoding.UTF8.GetBytes(exe + appName)) | 0x80000000u;

    /// <summary>The same value as stored in the "appid" field of shortcuts.vdf (signed int32).</summary>
    public static int VdfAppId(string exe, string appName) => unchecked((int)ShortId(exe, appName));

    /// <summary>64-bit id used by steam://rungameid/ and legacy Big Picture grids.</summary>
    public static ulong LongId(uint shortId) => ((ulong)shortId << 32) | 0x02000000UL;

    /// <summary>The unsigned id of an existing shortcut, read from its stored appid.</summary>
    public static uint FromVdf(long storedAppId) => unchecked((uint)(int)storedAppId);
}

/// <summary>CRC-32 (IEEE 802.3, the same as zlib's crc32). Check value of "123456789" is 0xCBF43926.</summary>
public static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data) crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }
}
