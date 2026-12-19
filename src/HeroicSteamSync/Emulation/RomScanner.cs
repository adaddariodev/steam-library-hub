using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace HeroicSteamSync.Emulation;

/// <summary>One game found in a ROM folder: its system, the file an emulator opens, and its name in Steam.</summary>
/// <param name="FileTitle">The file's own name (region and version tags kept), used when two games would get the same name.</param>
public sealed record RomFile(string SystemId, string Path, string Title, string FileTitle);

/// <summary>What a scan of the ROM folders found.</summary>
public sealed class RomScan
{
    public List<RomFile> Games { get; } = new();
    /// <summary>Files that look like games of several systems (.iso, .chd, .zip...) in a folder not named after a system.</summary>
    public List<string> Unclear { get; } = new();
    /// <summary>ROM folders that aren't there (a drive that isn't connected, a folder that was moved).</summary>
    public List<string> MissingFolders { get; } = new();
    /// <summary>Games left out because another file of the same game was kept (same name in the same system).</summary>
    public List<(RomFile Game, string Reason)> Duplicates { get; } = new();
}

/// <summary>
/// Finds the games in ROM folders. A game's system comes from the name of the folder it is in (or of a folder above
/// it), as every emulator front-end lays them out: "snes", "psx", "Nintendo - Game Boy Advance", "PlayStation 2"...
/// Outside such folders, file types only one system uses (.sfc, .gba, .nsp...) are enough, and for .iso, .rvz,
/// .bin, .cue and .pbp the file's own header says whether it's a GameCube, Wii, PSP, PS1, PS2, Xbox, Genesis, Saturn
/// or Sega CD game. Multi-disc games count once: a .m3u playlist wins over its discs, a .cue / .gdi over its track
/// files, and without a playlist disc 1 is kept. PS3 (PS3_GAME\USRDIR\EBOOT.BIN), Wii U (code\*.rpx) and Xbox 360
/// (default.xex) game folders count as one game each. Switch updates and DLC are left out.
/// </summary>
public static partial class RomScanner
{
    private const int MaxDepth = 8;

    /// <summary>Folders that hold emulator data, not games (compared as <see cref="EmulatorCatalog.FolderKey"/>).</summary>
    private static readonly HashSet<string> NotGames = new(StringComparer.Ordinal)
    {
        "bios", "system", "firmware", "keys", "media", "images", "downloadedimages", "downloadedmedia", "videos", "video",
        "manuals", "manual", "screenshots", "snap", "snaps", "boxart", "boxarts", "covers", "titles", "marquees", "wheel",
        "fanart", "artwork", "saves", "save", "savestates", "states", "cheats", "patches", "updates", "update", "dlc",
        "themes", "textures", "shaders", "mods", "emulators", "emulator", "emus", "cores", "retroarch",
    };

    /// <summary>Shared file types that are mostly something else (documents, playlists, archives of other programs, BIOS files).</summary>
    private static readonly HashSet<string> NotWorthReporting = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bin", ".md", ".vb", ".rom", ".dsk", ".cas", ".gz", ".m3u", ".img", ".dmg", ".cue", ".xex", ".rpx",
    };

    private static readonly EnumerationOptions Listing = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        ReturnSpecialDirectories = false,
    };

    public static RomScan Scan(IEnumerable<string> folders)
    {
        var scan = new RomScan();
        var candidates = new List<(string Path, GameSystem System)>();
        var folderGames = new List<RomFile>();
        foreach (var raw in folders.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var root = Path.TrimEndingDirectorySeparator(raw.Trim());
            if (!Directory.Exists(root)) { scan.MissingFolders.Add(root); continue; }
            Walk(root, EmulatorCatalog.SystemOfFolder(Path.GetFileName(root)), 0, candidates, folderGames, scan.Unclear);
        }

        // Track files of a .cue / .gdi and the discs of a .m3u are opened through it.
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, _) in candidates)
            foreach (var r in ReferencedFiles(path)) referenced.Add(r);
        var files = candidates.Where(c => !referenced.Contains(Path.GetFullPath(c.Path))).ToList();

        // Disc 2, 3... of a game without a playlist: disc 1 starts it.
        var discs = files.Select(f => (f.Path, f.System, Disc: DiscOf(Path.GetFileNameWithoutExtension(f.Path))))
            .Where(x => x.Disc.Number > 0)
            .GroupBy(x => (x.System.Id, Dir: Path.GetDirectoryName(x.Path)!.ToLowerInvariant(), Base: x.Disc.Base.ToLowerInvariant(),
                Ext: Path.GetExtension(x.Path).ToLowerInvariant()));
        var laterDiscs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in discs)
            foreach (var later in g.OrderBy(x => x.Disc.Number).Skip(1)) laterDiscs.Add(later.Path);

        var games = folderGames.ToList();
        foreach (var (path, system) in files)
        {
            if (laterDiscs.Contains(path)) continue;
            var name = Path.GetFileNameWithoutExtension(path);
            if (system.Id == "switch" && IsSwitchUpdateOrDlc(name)) continue;
            var disc = DiscOf(name);
            var fileTitle = FileTitle(disc.Number > 0 ? disc.Base : name);
            games.Add(new RomFile(system.Id, path, CleanTitle(fileTitle), fileTitle));
        }
        scan.Games.AddRange(Deduplicate(games, scan.Duplicates));
        return scan;
    }

    private static void Walk(string dir, GameSystem? system, int depth, List<(string, GameSystem)> candidates,
        List<RomFile> folderGames, List<string> unclear)
    {
        if (depth > MaxDepth) return;
        if (FolderGame(dir) is { } game) { folderGames.Add(game); return; }

        IEnumerable<string> files, subdirs;
        try
        {
            files = Directory.EnumerateFiles(dir, "*", Listing).ToList();
            subdirs = Directory.EnumerateDirectories(dir, "*", Listing).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }

        foreach (var file in files)
        {
            var ext = Path.GetExtension(file);
            if (ext.Length < 2) continue;
            var s = system ?? EmulatorCatalog.SystemOfExtension(ext) ?? Probe(file);
            if (s is null)
            {
                if (!NotWorthReporting.Contains(ext) && EmulatorCatalog.Systems.Any(x => x.Accepts(ext))) unclear.Add(file);
                continue;
            }
            if (s.Accepts(ext)) candidates.Add((file, s));
        }
        foreach (var sub in subdirs)
        {
            var name = Path.GetFileName(sub);
            if (name.StartsWith('.') || NotGames.Contains(EmulatorCatalog.FolderKey(name))) continue;
            Walk(sub, EmulatorCatalog.SystemOfFolder(name) ?? system, depth + 1, candidates, folderGames, unclear);
        }
    }

    // ------------------------------------------------------------------ games that are folders

    /// <summary>A PS3, Wii U or Xbox 360 game kept as a folder, or null.</summary>
    internal static RomFile? FolderGame(string dir)
    {
        string folderName = Path.GetFileName(dir.TrimEnd('\\', '/'));
        // PS3 disc game: <game>\PS3_GAME\USRDIR\EBOOT.BIN, title in PS3_GAME\PARAM.SFO
        var eboot = Path.Combine(dir, "PS3_GAME", "USRDIR", "EBOOT.BIN");
        if (File.Exists(eboot))
            return Folder("ps3", eboot, SfoTitle(Path.Combine(dir, "PS3_GAME", "PARAM.SFO")) ?? folderName);
        // PS3 game from the PlayStation Store: <id>\USRDIR\EBOOT.BIN with PARAM.SFO of a game (not an update or data)
        eboot = Path.Combine(dir, "USRDIR", "EBOOT.BIN");
        var sfo = Path.Combine(dir, "PARAM.SFO");
        if (File.Exists(eboot) && File.Exists(sfo))
        {
            var fields = ReadSfo(sfo);
            if (fields is null || fields.GetValueOrDefault("CATEGORY") is not ("HG" or "DG")) return null;
            return Folder("ps3", eboot, fields.GetValueOrDefault("TITLE") is { Length: > 0 } t ? Tidy(t) : folderName);
        }
        // Wii U game in loadiine / "extracted" form: <game>\code\<name>.rpx, title in meta\meta.xml
        var code = Path.Combine(dir, "code");
        if (Directory.Exists(code) && Directory.Exists(Path.Combine(dir, "meta")))
        {
            var rpx = SafeFiles(code, "*.rpx").FirstOrDefault();
            if (rpx is not null) return Folder("wiiu", rpx, WiiUTitle(Path.Combine(dir, "meta", "meta.xml")) ?? folderName);
        }
        // Xbox 360 extracted game: <game>\default.xex
        var xex = Path.Combine(dir, "default.xex");
        if (File.Exists(xex)) return Folder("xbox360", xex, folderName);
        return null;

        static RomFile Folder(string system, string path, string title)
        {
            var fileTitle = FileTitle(title);
            return new RomFile(system, path, CleanTitle(fileTitle), fileTitle);
        }
    }

    private static IEnumerable<string> SafeFiles(string dir, string pattern)
    {
        try { return Directory.EnumerateFiles(dir, pattern, Listing).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    internal static string? SfoTitle(string path) =>
        ReadSfo(path)?.GetValueOrDefault("TITLE") is { Length: > 0 } t ? Tidy(t) : null;

    /// <summary>
    /// A PlayStation PARAM.SFO: "\0PSF", version, key table offset, data table offset, entry count, then 16-byte
    /// entries (key offset u16, format u16, length u32, max length u32, data offset u32). Only text values are kept.
    /// </summary>
    internal static Dictionary<string, string>? ReadSfo(string path)
    {
        try { return ParseSfo(File.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static Dictionary<string, string>? ParseSfo(ReadOnlySpan<byte> b)
    {
        if (b.Length < 20 || b[0] != 0 || b[1] != (byte)'P' || b[2] != (byte)'S' || b[3] != (byte)'F') return null;
        int keys = (int)BinaryPrimitives.ReadUInt32LittleEndian(b[8..]);
        int data = (int)BinaryPrimitives.ReadUInt32LittleEndian(b[12..]);
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(b[16..]);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < count && 20 + i * 16 + 16 <= b.Length; i++)
        {
            var e = b.Slice(20 + i * 16, 16);
            int keyAt = keys + BinaryPrimitives.ReadUInt16LittleEndian(e);
            int format = BinaryPrimitives.ReadUInt16LittleEndian(e[2..]);
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(e[4..]);
            int valueAt = data + (int)BinaryPrimitives.ReadUInt32LittleEndian(e[12..]);
            if (keyAt >= b.Length || valueAt < 0 || length < 0 || valueAt + length > b.Length) continue;
            int keyEnd = b[keyAt..].IndexOf((byte)0);
            if (keyEnd < 0) continue;
            string key = Encoding.ASCII.GetString(b.Slice(keyAt, keyEnd));
            if (format is 0x0204 or 0x0004) result[key] = Encoding.UTF8.GetString(b.Slice(valueAt, length)).TrimEnd('\0');
        }
        return result;
    }

    internal static string? WiiUTitle(string metaXml)
    {
        try
        {
            var text = File.ReadAllText(metaXml);
            var m = WiiULongName().Match(text);
            if (!m.Success) return null;
            var parts = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return parts.Length == 0 ? null : Tidy(string.Join(": ", parts));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // ------------------------------------------------------------------ playlists, cue sheets, discs

    /// <summary>The files a .m3u, .cue or .gdi opens (full paths); empty for other files.</summary>
    internal static IEnumerable<string> ReferencedFiles(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".m3u" or ".cue" or ".gdi")) return Array.Empty<string>();
        string[] lines;
        try
        {
            if (new FileInfo(path).Length > 1_000_000) return Array.Empty<string>();
            lines = File.ReadAllLines(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var names = new List<string>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            switch (ext)
            {
                case ".m3u":
                    if (!line.StartsWith('#')) names.Add(line);
                    break;
                case ".cue":
                    var m = CueFile().Match(line);
                    if (m.Success) names.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
                    break;
                default: // .gdi: "<track> <lba> <type> <sector size> <file> <offset>", file quoted when it has spaces
                    var g = GdiFile().Match(line);
                    if (g.Success) names.Add(g.Groups[1].Success ? g.Groups[1].Value : g.Groups[2].Value);
                    break;
            }
        }
        var result = new List<string>();
        foreach (var n in names)
        {
            try { result.Add(Path.GetFullPath(Path.Combine(dir, n.Replace('/', Path.DirectorySeparatorChar)))); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        return result;
    }

    /// <summary>"Final Fantasy VII (USA) (Disc 2)" → (2, "Final Fantasy VII (USA)"); no disc tag → (0, name).</summary>
    internal static (int Number, string Base) DiscOf(string name)
    {
        var m = DiscTag().Match(name);
        if (!m.Success) return (0, name);
        return (int.Parse(m.Groups[1].Value), (name[..m.Index] + name[(m.Index + m.Length)..]).Trim());
    }

    /// <summary>Switch updates (title id ending in 800) and DLC (any other ending but 000) aren't games of their own.</summary>
    internal static bool IsSwitchUpdateOrDlc(string name)
    {
        if (SwitchTag().IsMatch(name)) return true;
        var m = SwitchTitleId().Match(name);
        return m.Success && !m.Groups[1].Value.EndsWith("000", StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ names

    /// <summary>The file's name as a readable title, tags kept: underscores become spaces in names without spaces.</summary>
    internal static string FileTitle(string name)
    {
        name = name.Trim();
        if (!name.Contains(' ') && name.Contains('_')) name = name.Replace('_', ' ');
        return Tidy(name);
    }

    /// <summary>
    /// The name a game gets in Steam: "Legend of Zelda, The - A Link to the Past (USA) (Rev 1)" →
    /// "The Legend of Zelda: A Link to the Past". Region, language, version and dump tags in () and [] are dropped,
    /// a trailing ", The" / ", A" / ", An" moves to the front, and the first " - " becomes ": ".
    /// </summary>
    internal static string CleanTitle(string name)
    {
        var s = Tidy(Tags().Replace(FileTitle(name), " "));
        s = Article().Replace(s, "$2 $1$3");
        int dash = s.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0) s = s[..dash] + ": " + s[(dash + 3)..];
        s = Tidy(s);
        return s.Length > 0 ? s : Tidy(name);
    }

    private static string Tidy(string s) => Spaces().Replace(s.Replace('\r', ' ').Replace('\n', ' '), " ").Trim();

    /// <summary>
    /// Two games of one system with the same title (two regions, a .cue and a .chd of the same disc) would get the same
    /// Steam name: they keep their file names instead. When even those are equal, the file type listed first for the
    /// system wins (.chd over .cue, for example) and the others are left out.
    /// </summary>
    private static List<RomFile> Deduplicate(List<RomFile> games, List<(RomFile, string)> duplicates)
    {
        var result = new List<RomFile>();
        foreach (var bySystem in games.GroupBy(g => g.SystemId))
        {
            var system = EmulatorCatalog.System(bySystem.Key)!;
            int Rank(RomFile g)
            {
                int i = Array.FindIndex(system.Extensions, e => e.Equals(Path.GetExtension(g.Path), StringComparison.OrdinalIgnoreCase));
                return i < 0 ? int.MaxValue : i;
            }
            foreach (var sameTitle in bySystem.GroupBy(g => SteamStore.Normalize(g.Title)))
            {
                var list = sameTitle.ToList();
                if (list.Count > 1) list = list.Select(g => g with { Title = g.FileTitle }).ToList();
                foreach (var sameName in list.GroupBy(g => SteamStore.Normalize(g.Title)))
                {
                    var ordered = sameName.OrderBy(Rank).ThenBy(g => g.Path, StringComparer.OrdinalIgnoreCase).ToList();
                    result.Add(ordered[0]);
                    foreach (var other in ordered.Skip(1)) duplicates.Add((other, $"the same game as {ordered[0].Path}"));
                }
            }
        }
        return result.OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ------------------------------------------------------------------ what's inside a disc image

    /// <summary>
    /// The system of a disc image or ROM whose file type several systems use, from its first bytes: GameCube and Wii
    /// discs (.iso/.gcm/.ciso, Dolphin's .rvz/.wia/.gcz), PSP/PS2/Xbox discs (.iso), PS1/Saturn/Sega CD discs (.cue/.bin)
    /// and Genesis cartridges (.bin), PSP and PS1 EBOOT.PBP files. Null when it can't tell.
    /// </summary>
    internal static GameSystem? Probe(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".iso" or ".gcm" or ".ciso" or ".rvz" or ".wia" or ".gcz" or ".bin" or ".cue" or ".pbp" or ".m3u")) return null;
        try
        {
            if (ext is ".cue" or ".m3u")
            {
                var first = ReferencedFiles(path).FirstOrDefault(File.Exists);
                var s = first is null ? null : Probe(first);
                // A playlist or cue sheet only for the systems whose emulators open it.
                return s is not null && s.Accepts(ext) ? s : null;
            }
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.RandomAccess);
            byte[] Read(long offset, int count)
            {
                if (offset + count > f.Length) return Array.Empty<byte>();
                var buf = new byte[count];
                f.Position = offset;
                f.ReadExactly(buf);
                return buf;
            }
            switch (ext)
            {
                case ".rvz" or ".wia": // file head is 0x48 bytes; the disc struct starts with disc_type (1 GameCube, 2 Wii)
                {
                    var h = Read(0, 0x4C);
                    if (h.Length == 0 || !(Ascii(h, 0, 3) is "RVZ" or "WIA")) return null;
                    return BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(0x48)) switch { 1 => Sys("gc"), 2 => Sys("wii"), _ => null };
                }
                case ".gcz": // magic 0xB10BC001, then sub_type (0 GameCube, 1 Wii)
                {
                    var h = Read(0, 8);
                    if (h.Length == 0 || BinaryPrimitives.ReadUInt32LittleEndian(h) != 0xB10BC001) return null;
                    return BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(4)) switch { 0 => Sys("gc"), 1 => Sys("wii"), _ => null };
                }
                case ".ciso": // Dolphin's CISO: the disc starts after a 0x8000-byte header
                    return Nintendo(Read(0x8000, 0x20));
                case ".pbp":
                {
                    var h = Read(0, 0x10);
                    if (h.Length == 0 || h[0] != 0 || Ascii(h, 1, 3) != "PBP") return null;
                    int sfoAt = (int)BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(8));
                    int sfoEnd = (int)BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(12));
                    if (sfoEnd <= sfoAt || sfoEnd - sfoAt > 65536) return null;
                    var cat = ParseSfo(Read(sfoAt, sfoEnd - sfoAt))?.GetValueOrDefault("CATEGORY");
                    return cat is null ? null : cat == "ME" ? Sys("psx") : Sys("psp");
                }
            }
            // .iso, .gcm, .bin
            if (Nintendo(Read(0, 0x20)) is { } n) return ext == ".bin" ? null : n;
            if (ext != ".bin")
            {
                var pvd = Read(0x8000, 0x28);
                if (pvd.Length > 0 && Ascii(pvd, 1, 5) == "CD001")
                {
                    var systemId = Ascii(pvd, 8, 32).Trim();
                    if (systemId.StartsWith("PSP GAME", StringComparison.Ordinal)) return Sys("psp");
                    if (systemId.StartsWith("PLAYSTATION", StringComparison.Ordinal)) return Sys("ps2");
                }
                var xdvd = Read(0x10000, 20);
                if (xdvd.Length > 0 && Ascii(xdvd, 0, 20) == "MICROSOFT*XBOX*MEDIA") return Sys("xbox");
                return null;
            }
            // .bin: a raw CD image (2352-byte sectors) or a cartridge
            var start = Read(0, 0x120);
            if (start.Length == 0) return null;
            if (start[0] == 0 && start.AsSpan(1, 10).ToArray().All(x => x == 0xFF) && start[11] == 0)
            {
                var sector0 = Ascii(start, 16, 16);
                if (sector0.StartsWith("SEGA SEGASATURN", StringComparison.Ordinal)) return Sys("saturn");
                if (sector0.StartsWith("SEGADISCSYSTEM", StringComparison.Ordinal)) return Sys("segacd");
                foreach (int header in new[] { 24, 16 }) // mode 2 (PlayStation) or mode 1
                {
                    var pvd = Read(16 * 2352 + header, 0x28);
                    if (pvd.Length > 0 && Ascii(pvd, 1, 5) == "CD001" && Ascii(pvd, 8, 32).Trim().StartsWith("PLAYSTATION", StringComparison.Ordinal))
                        return Sys("psx");
                }
                return null;
            }
            var cart = Ascii(start, 0x100, 16);
            return cart.StartsWith("SEGA", StringComparison.Ordinal) && (cart.Contains("GENESIS") || cart.Contains("MEGA DRIVE") || cart.Contains("MEGADRIVE"))
                ? Sys("genesis") : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return null; }

        static GameSystem? Nintendo(byte[] h)
        {
            if (h.Length < 0x20) return null;
            if (BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(0x18)) == 0x5D1C9EA3) return Sys("wii");
            if (BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(0x1C)) == 0xC2339F3D) return Sys("gc");
            return null;
        }
        static GameSystem Sys(string id) => EmulatorCatalog.System(id)!;
        static string Ascii(byte[] b, int at, int count) =>
            b.Length < at + count ? "" : new string(b.AsSpan(at, count).ToArray().Select(x => x is >= 32 and < 127 ? (char)x : ' ').ToArray());
    }

    [GeneratedRegex(@"\s*[\(\[](?:Disc|Disk|CD|DVD)\s*(\d+)(?:\s*of\s*\d+)?[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex DiscTag();
    [GeneratedRegex(@"[\(\[][^\(\)\[\]]*[\)\]]")]
    private static partial Regex Tags();
    [GeneratedRegex(@"^(.+?), (The|A|An)( - .*)?$")]
    private static partial Regex Article();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
    [GeneratedRegex("^FILE\\s+(?:\"([^\"]+)\"|(\\S+))", RegexOptions.IgnoreCase)]
    private static partial Regex CueFile();
    [GeneratedRegex("^\\d+\\s+\\d+\\s+\\d+\\s+\\d+\\s+(?:\"([^\"]+)\"|(\\S+))")]
    private static partial Regex GdiFile();
    [GeneratedRegex(@"\[(?:UPD|Update|DLC)\]|\((?:Update|DLC)\)", RegexOptions.IgnoreCase)]
    private static partial Regex SwitchTag();
    [GeneratedRegex(@"\[(0100[0-9A-Fa-f]{12})\]")]
    private static partial Regex SwitchTitleId();
    [GeneratedRegex(@"<longname_en[^>]*>([^<]*)</longname_en>")]
    private static partial Regex WiiULongName();
}
