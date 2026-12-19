namespace HeroicSteamSync.Emulation;

/// <summary>
/// One emulator program: the names its exe has on Windows and the command line that starts a game in it.
/// In <see cref="Args"/>, "{rom}" is the game's file and "{core}" the RetroArch core (a dll in RetroArch's cores folder).
/// The command lines are the ones these emulators document, and the ones Steam ROM Manager's presets use.
/// </summary>
public sealed record EmulatorInfo(string Id, string Name, string[] ExeNames, string[] Args, string? Download = null);

/// <summary>An emulator for a system: a standalone emulator, or RetroArch with one of these cores (best first).</summary>
public sealed record EmulatorChoice(string EmulatorId, params string[] Cores);

/// <summary>
/// A game system: its name, the folder names a ROM folder usually has for it (Steam ROM Manager, EmuDeck, ES-DE,
/// RetroBat, LaunchBox and No-Intro names, compared in lower case with letters and digits only), the file types
/// of its games, and the emulators that play them, best first.
/// </summary>
public sealed record GameSystem(string Id, string Name, string Label, string[] Folders, string[] Extensions, EmulatorChoice[] Emulators)
{
    public bool Accepts(string extension) => Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
}

public static class EmulatorCatalog
{
    public const string RetroArch = "retroarch";

    public static readonly IReadOnlyList<EmulatorInfo> Emulators = new EmulatorInfo[]
    {
        new(RetroArch, "RetroArch", new[] { "retroarch.exe" }, new[] { "-L", "{core}", "{rom}" }, "https://www.retroarch.com"),
        new("dolphin", "Dolphin", new[] { "Dolphin.exe" }, new[] { "-b", "-e", "{rom}" }, "https://dolphin-emu.org"),
        new("pcsx2", "PCSX2", new[] { "pcsx2-qt.exe", "pcsx2-qtx64.exe", "pcsx2-qtx64-avx2.exe" }, new[] { "{rom}", "-batch", "-fullscreen", "-nogui" }, "https://pcsx2.net"),
        new("duckstation", "DuckStation", new[] { "duckstation-qt-x64-ReleaseLTCG.exe", "duckstation-qt-ARM64-ReleaseLTCG.exe" }, new[] { "-batch", "-fullscreen", "{rom}" }, "https://www.duckstation.org"),
        new("ppsspp", "PPSSPP", new[] { "PPSSPPWindows64.exe", "PPSSPPWindows.exe", "PPSSPPWindowsARM64.exe" }, new[] { "--fullscreen", "{rom}" }, "https://www.ppsspp.org"),
        new("cemu", "Cemu", new[] { "Cemu.exe" }, new[] { "-f", "-g", "{rom}" }, "https://cemu.info"),
        new("rpcs3", "RPCS3", new[] { "rpcs3.exe" }, new[] { "--no-gui", "{rom}" }, "https://rpcs3.net"),
        new("ryujinx", "Ryujinx", new[] { "Ryujinx.exe" }, new[] { "--fullscreen", "{rom}" }),
        new("eden", "Eden", new[] { "eden.exe" }, new[] { "--fullscreen", "{rom}" }),
        new("citron", "Citron", new[] { "citron.exe" }, new[] { "-f", "-g", "{rom}" }),
        new("sudachi", "Sudachi", new[] { "sudachi.exe" }, new[] { "-f", "-g", "{rom}" }),
        new("suyu", "suyu", new[] { "suyu.exe" }, new[] { "-f", "-g", "{rom}" }),
        new("yuzu", "yuzu", new[] { "yuzu.exe" }, new[] { "-f", "-g", "{rom}" }),
        new("azahar", "Azahar", new[] { "azahar.exe" }, new[] { "-f", "{rom}" }, "https://azahar-emu.org"),
        new("lime3ds", "Lime3DS", new[] { "lime3ds.exe", "lime3ds-gui.exe" }, new[] { "{rom}" }),
        new("citra", "Citra", new[] { "citra-qt.exe" }, new[] { "{rom}" }),
        new("melonds", "melonDS", new[] { "melonDS.exe" }, new[] { "{rom}" }, "https://melonds.kuribo64.net"),
        new("mgba", "mGBA", new[] { "mGBA.exe" }, new[] { "-f", "{rom}" }, "https://mgba.io"),
        new("xemu", "xemu", new[] { "xemu.exe" }, new[] { "-full-screen", "-dvd_path", "{rom}" }, "https://xemu.app"),
        new("xenia", "Xenia", new[] { "xenia_canary.exe", "xenia.exe" }, new[] { "{rom}" }, "https://xenia.jp"),
        new("flycast", "Flycast", new[] { "flycast.exe" }, new[] { "{rom}" }),
        new("redream", "Redream", new[] { "redream.exe" }, new[] { "{rom}" }),
        new("project64", "Project64", new[] { "Project64.exe" }, new[] { "{rom}" }),
        new("rmg", "Rosalie's Mupen GUI", new[] { "RMG.exe" }, new[] { "--fullscreen", "--nogui", "--quit-after-emulation", "{rom}" }),
        new("mesen", "Mesen", new[] { "Mesen.exe" }, new[] { "{rom}" }),
        new("snes9x", "Snes9x", new[] { "snes9x-x64.exe", "snes9x.exe" }, new[] { "{rom}" }),
    };

    private static readonly string[] Packed = { ".zip", ".7z" };
    private static string[] Cart(params string[] ext) => ext.Concat(Packed).ToArray();
    private static EmulatorChoice RA(params string[] cores) => new(RetroArch, cores);
    private static EmulatorChoice Emu(string id) => new(id);
    private static readonly EmulatorChoice[] Switch = { Emu("ryujinx"), Emu("eden"), Emu("citron"), Emu("sudachi"), Emu("suyu"), Emu("yuzu") };

    public static readonly IReadOnlyList<GameSystem> Systems = new GameSystem[]
    {
        new("nes", "Nintendo Entertainment System", "NES", new[] { "nes", "famicom", "fds", "nintendo", "nintendoentertainmentsystem", "nintendonintendoentertainmentsystem", "nintendofamicomdisksystem", "nintendofamicom" },
            Cart(".nes", ".fds", ".unf", ".unif"), new[] { RA("mesen", "nestopia", "fceumm", "quicknes"), Emu("mesen") }),
        new("snes", "Super Nintendo", "SNES", new[] { "snes", "sfc", "supernintendo", "superfamicom", "supernes", "supernintendoentertainmentsystem", "nintendosupernintendoentertainmentsystem", "nintendosnes", "nintendosuperfamicom", "snesna" },
            Cart(".sfc", ".smc", ".fig", ".swc", ".bs"), new[] { RA("snes9x", "bsnes", "bsnes_hd_beta", "mesen-s"), Emu("snes9x"), Emu("mesen") }),
        new("n64", "Nintendo 64", "N64", new[] { "n64", "nintendo64", "nintendonintendo64" },
            Cart(".z64", ".n64", ".v64", ".ndd"), new[] { RA("mupen64plus_next", "parallel_n64"), Emu("rmg"), Emu("project64") }),
        new("gb", "Game Boy", "Game Boy", new[] { "gb", "gameboy", "nintendogameboy" },
            Cart(".gb", ".sgb", ".dmg"), new[] { RA("gambatte", "sameboy", "mgba", "gearboy"), Emu("mgba") }),
        new("gbc", "Game Boy Color", "Game Boy Color", new[] { "gbc", "gameboycolor", "nintendogameboycolor" },
            Cart(".gbc"), new[] { RA("gambatte", "sameboy", "mgba", "gearboy"), Emu("mgba") }),
        new("gba", "Game Boy Advance", "GBA", new[] { "gba", "gameboyadvance", "nintendogameboyadvance" },
            Cart(".gba", ".agb"), new[] { RA("mgba", "vba_next", "vbam", "gpsp"), Emu("mgba") }),
        new("nds", "Nintendo DS", "DS", new[] { "nds", "ds", "nintendods", "nintendonintendods" },
            Cart(".nds"), new[] { Emu("melonds"), RA("melondsds", "melonds", "desmume") }),
        new("n3ds", "Nintendo 3DS", "3DS", new[] { "3ds", "n3ds", "nintendo3ds", "nintendonintendo3ds" },
            new[] { ".3ds", ".cci", ".cxi", ".3dsx" }, new[] { Emu("azahar"), Emu("lime3ds"), Emu("citra"), RA("citra") }),
        new("gc", "GameCube", "GameCube", new[] { "gc", "gamecube", "ngc", "nintendogamecube" },
            new[] { ".rvz", ".gcm", ".gcz", ".iso", ".ciso", ".wia" }, new[] { Emu("dolphin"), RA("dolphin") }),
        new("wii", "Wii", "Wii", new[] { "wii", "nintendowii" },
            new[] { ".rvz", ".wbfs", ".iso", ".ciso", ".gcz", ".wia", ".wad" }, new[] { Emu("dolphin"), RA("dolphin") }),
        new("wiiu", "Wii U", "Wii U", new[] { "wiiu", "nintendowiiu" },
            new[] { ".wua", ".wux", ".wud", ".rpx" }, new[] { Emu("cemu") }),
        new("switch", "Nintendo Switch", "Switch", new[] { "switch", "nintendoswitch", "nsw" },
            new[] { ".nsp", ".xci", ".nsz", ".xcz" }, Switch),
        new("psx", "PlayStation", "PS1", new[] { "psx", "ps1", "playstation", "playstation1", "sonyplaystation", "sonyplaystation1" },
            new[] { ".m3u", ".chd", ".cue", ".pbp", ".ccd", ".mds", ".ecm", ".iso", ".img", ".bin" },
            new[] { Emu("duckstation"), RA("swanstation", "mednafen_psx_hw", "pcsx_rearmed", "mednafen_psx") }),
        new("ps2", "PlayStation 2", "PS2", new[] { "ps2", "playstation2", "sonyplaystation2" },
            new[] { ".chd", ".iso", ".cso", ".zso", ".gz", ".mdf", ".nrg", ".img", ".bin" }, new[] { Emu("pcsx2"), RA("pcsx2", "play") }),
        new("psp", "PlayStation Portable", "PSP", new[] { "psp", "playstationportable", "sonyplaystationportable" },
            new[] { ".iso", ".cso", ".pbp", ".chd" }, new[] { Emu("ppsspp"), RA("ppsspp") }),
        new("ps3", "PlayStation 3", "PS3", new[] { "ps3", "playstation3", "sonyplaystation3" },
            new[] { ".iso" }, new[] { Emu("rpcs3") }),
        new("genesis", "Sega Genesis / Mega Drive", "Genesis", new[] { "genesis", "megadrive", "md", "segagenesis", "segamegadrive", "segagenesismegadrive", "megadrivejp" },
            Cart(".md", ".gen", ".smd", ".bin", ".68k"), new[] { RA("genesis_plus_gx", "picodrive") }),
        new("mastersystem", "Sega Master System", "Master System", new[] { "mastersystem", "sms", "segamastersystem", "segamastersystemmarkiii", "markiii" },
            Cart(".sms"), new[] { RA("genesis_plus_gx", "picodrive", "gearsystem") }),
        new("gamegear", "Sega Game Gear", "Game Gear", new[] { "gamegear", "gg", "segagamegear" },
            Cart(".gg"), new[] { RA("genesis_plus_gx", "gearsystem") }),
        new("segacd", "Sega CD / Mega CD", "Sega CD", new[] { "segacd", "megacd", "segamegacd" },
            new[] { ".m3u", ".chd", ".cue", ".iso" }, new[] { RA("genesis_plus_gx", "picodrive") }),
        new("sega32x", "Sega 32X", "32X", new[] { "sega32x", "32x", "sega32x" },
            Cart(".32x"), new[] { RA("picodrive") }),
        new("saturn", "Sega Saturn", "Saturn", new[] { "saturn", "segasaturn" },
            new[] { ".m3u", ".chd", ".cue", ".ccd", ".mds", ".iso" }, new[] { RA("mednafen_saturn", "kronos", "yabasanshiro", "yabause") }),
        new("dreamcast", "Sega Dreamcast", "Dreamcast", new[] { "dreamcast", "dc", "segadreamcast" },
            new[] { ".m3u", ".chd", ".gdi", ".cdi", ".cue" }, new[] { Emu("flycast"), RA("flycast"), Emu("redream") }),
        new("pcengine", "PC Engine / TurboGrafx-16", "PC Engine", new[] { "pcengine", "pce", "tg16", "turbografx16", "turbografx", "necpcengine", "necturbografx16", "necpcenginetrubografx16", "supergrafx" },
            Cart(".pce", ".sgx"), new[] { RA("mednafen_pce_fast", "mednafen_pce") }),
        new("pcenginecd", "PC Engine CD / TurboGrafx-CD", "PC Engine CD", new[] { "pcenginecd", "pcecd", "tgcd", "turbografxcd", "necpcenginecd", "necturbografxcd" },
            new[] { ".m3u", ".chd", ".cue", ".ccd" }, new[] { RA("mednafen_pce_fast", "mednafen_pce") }),
        new("atari2600", "Atari 2600", "Atari 2600", new[] { "atari2600", "a2600", "2600" },
            Cart(".a26", ".bin"), new[] { RA("stella", "stella2014") }),
        new("atari7800", "Atari 7800", "Atari 7800", new[] { "atari7800", "a7800", "7800" },
            Cart(".a78"), new[] { RA("prosystem") }),
        new("lynx", "Atari Lynx", "Lynx", new[] { "lynx", "atarilynx" },
            Cart(".lnx"), new[] { RA("handy", "mednafen_lynx") }),
        new("jaguar", "Atari Jaguar", "Jaguar", new[] { "jaguar", "atarijaguar" },
            Cart(".j64", ".jag"), new[] { RA("virtualjaguar") }),
        new("ngp", "Neo Geo Pocket", "Neo Geo Pocket", new[] { "ngp", "ngpc", "neogeopocket", "neogeopocketcolor", "snkneogeopocket", "snkneogeopocketcolor" },
            Cart(".ngp", ".ngc"), new[] { RA("mednafen_ngp", "race") }),
        new("wonderswan", "WonderSwan", "WonderSwan", new[] { "wonderswan", "wonderswancolor", "ws", "wsc", "bandaiwonderswan", "bandaiwonderswancolor" },
            Cart(".ws", ".wsc", ".pc2"), new[] { RA("mednafen_wswan") }),
        new("virtualboy", "Virtual Boy", "Virtual Boy", new[] { "virtualboy", "vb", "nintendovirtualboy" },
            Cart(".vb", ".vboy"), new[] { RA("mednafen_vb") }),
        new("colecovision", "ColecoVision", "ColecoVision", new[] { "colecovision", "coleco" },
            Cart(".col", ".cv"), new[] { RA("gearcoleco", "bluemsx") }),
        new("msx", "MSX", "MSX", new[] { "msx", "msx1", "msx2", "microsoftmsx", "microsoftmsx2" },
            Cart(".mx1", ".mx2", ".rom", ".dsk", ".cas"), new[] { RA("bluemsx", "fmsx") }),
        new("3do", "3DO", "3DO", new[] { "3do", "panasonic3do" },
            new[] { ".chd", ".cue", ".iso" }, new[] { RA("opera") }),
        new("xbox", "Xbox", "Xbox", new[] { "xbox", "microsoftxbox" },
            new[] { ".iso" }, new[] { Emu("xemu") }),
        new("xbox360", "Xbox 360", "Xbox 360", new[] { "xbox360", "x360", "microsoftxbox360" },
            new[] { ".iso", ".zar", ".xex" }, new[] { Emu("xenia") }),
    };

    /// <summary>
    /// File types that several systems or other programs use (".iso", ".bin", ".zip", README ".md", ...): a file of
    /// these types is a game only in a folder named after its system, or when its content says which system it's for.
    /// </summary>
    internal static readonly HashSet<string> Ambiguous = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".iso", ".bin", ".img", ".chd", ".cue", ".ccd", ".mds", ".mdf", ".nrg", ".ecm", ".m3u", ".gz",
        ".cso", ".zso", ".pbp", ".ciso", ".rvz", ".gcz", ".wia", ".wad", ".rom", ".dsk", ".cas", ".dmg", ".md", ".vb",
        ".bs", ".cv", ".rpx", ".xex", ".pc2",
    };

    private static readonly Dictionary<string, EmulatorInfo> ById = Emulators.ToDictionary(e => e.Id, StringComparer.Ordinal);
    private static readonly Dictionary<string, GameSystem> SystemById = Systems.ToDictionary(s => s.Id, StringComparer.Ordinal);

    /// <summary>File type → the only system that uses it (types in <see cref="Ambiguous"/> are left out).</summary>
    private static readonly Dictionary<string, GameSystem> ByUniqueExtension = Systems
        .SelectMany(s => s.Extensions.Select(e => (Ext: e.ToLowerInvariant(), System: s)))
        .Where(x => !Ambiguous.Contains(x.Ext))
        .GroupBy(x => x.Ext)
        .Where(g => g.Select(x => x.System.Id).Distinct().Count() == 1)
        .ToDictionary(g => g.Key, g => g.First().System, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, GameSystem> ByFolder = Systems
        .SelectMany(s => s.Folders.Select(f => (Name: f, System: s)))
        .GroupBy(x => x.Name)
        .ToDictionary(g => g.Key, g => g.First().System, StringComparer.Ordinal);

    public static EmulatorInfo Emulator(string id) => ById[id];
    public static EmulatorInfo? FindEmulator(string id) => ById.GetValueOrDefault(id);
    public static GameSystem? System(string id) => SystemById.GetValueOrDefault(id);

    /// <summary>The system a folder is named after ("snes", "Super Nintendo", "Nintendo - Game Boy Advance"), or null.</summary>
    public static GameSystem? SystemOfFolder(string folderName)
    {
        var key = FolderKey(folderName);
        return key.Length == 0 ? null : ByFolder.GetValueOrDefault(key);
    }

    /// <summary>The system of a file type only one system uses (".sfc" → SNES), or null.</summary>
    public static GameSystem? SystemOfExtension(string extension) => ByUniqueExtension.GetValueOrDefault(extension);

    /// <summary>Lower case, letters and digits only: "Nintendo - Super Nintendo Entertainment System" → "nintendosupernintendoentertainmentsystem".</summary>
    internal static string FolderKey(string name) => new(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
