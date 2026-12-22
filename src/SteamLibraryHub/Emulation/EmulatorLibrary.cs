using SteamLibraryHub.Library;

namespace SteamLibraryHub.Emulation;

/// <summary>
/// The link an emulator game's Steam shortcut holds: "emulator://&lt;system&gt;/&lt;full path of the game's file&gt;",
/// run as "SteamLibraryHub.exe play "emulator://snes/D:\ROMs\snes\Super Mario World (USA).sfc"". The emulator is
/// chosen when you press Play, so the shortcut keeps working when an emulator is moved, updated or replaced.
/// </summary>
public static class EmulatorLink
{
    public const string Scheme = "emulator://";

    public static string Make(string systemId, string romPath) => $"{Scheme}{systemId}/{romPath}";

    public static (string SystemId, string RomPath)? Parse(string link)
    {
        if (!link.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = link[Scheme.Length..];
        int slash = rest.IndexOf('/');
        if (slash <= 0 || slash == rest.Length - 1) return null;
        var system = rest[..slash].ToLowerInvariant();
        return EmulatorCatalog.System(system) is null ? null : (system, rest[(slash + 1)..]);
    }
}

/// <summary>Your emulator games: the games in your ROM folders whose system has an emulator on this PC.</summary>
public sealed class EmulatorLibrary
{
    public required List<LibraryGame> Games { get; init; }
    /// <summary>Lines for the sync's "Reading your game libraries" section ("[!!] " marks a warning, four spaces a detail).</summary>
    public required List<string> Lines { get; init; }
    /// <summary>Every game file found, also those without an emulator: shortcuts of other files are removed.</summary>
    public required HashSet<string> RomPaths { get; init; }
    /// <summary>False when a ROM folder isn't there: then no emulator shortcut is removed.</summary>
    public required bool Complete { get; init; }
    public required FoundEmulators Emulators { get; init; }
    /// <summary>Systems with games but no emulator on this PC, and how many games each.</summary>
    public required List<(GameSystem System, int Games)> WithoutEmulator { get; init; }

    public static EmulatorLibrary Read(IReadOnlyList<string> romFolders, IReadOnlyList<string> emulatorFolders, bool searchThisPc = true) =>
        From(romFolders, RomScanner.Scan(romFolders), EmulatorFinder.Find(emulatorFolders, romFolders, searchThisPc));

    public static EmulatorLibrary From(IReadOnlyList<string> romFolders, RomScan scan, FoundEmulators emulators)
    {
        var lines = new List<string>();
        var games = new List<LibraryGame>();
        var without = new List<(GameSystem, int)>();
        var bySystem = scan.Games.GroupBy(g => g.SystemId)
            .Select(g => (System: EmulatorCatalog.System(g.Key)!, Games: g.ToList()))
            .OrderBy(x => x.System.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var details = new List<string>();
        foreach (var (system, roms) in bySystem)
        {
            var command = emulators.For(system);
            if (command is null)
            {
                without.Add((system, roms.Count));
                continue;
            }
            details.Add($"    {system.Name}: {Count(roms.Count)}, played with {command.Describe}");
            games.AddRange(roms.Select(r => new LibraryGame(GameSource.Emulator, r.Path, r.Title, true, null,
                EmulatorLink.Make(system.Id, r.Path), Platform: system.Label)));
        }

        string where = romFolders.Count == 1 ? romFolders[0] : string.Join(", ", romFolders);
        int systems = bySystem.Count - without.Count;
        if (scan.Games.Count == 0 && scan.MissingFolders.Count < romFolders.Count)
            lines.Add($"[!!] Emulator games ({where}): no games found. Put each system's games in a folder named after it, for example snes, psx or gc.");
        else if (scan.Games.Count > 0)
            lines.Add($"Emulator games ({where}): {Count(games.Count)} for {systems} {(systems == 1 ? "system" : "systems")}.");
        lines.AddRange(details);
        foreach (var (system, count) in without)
            lines.Add($"[!!] {system.Name}: {Count(count)} not added, no emulator for it was found. {emulators.Advice(system)}. " +
                      "If you have one in a folder the tool didn't look in, run the sync with --emulators-folder <that folder>.");
        if (scan.Unclear.Count > 0)
        {
            var types = string.Join(", ", scan.Unclear.Select(p => Path.GetExtension(p).ToLowerInvariant()).Distinct().Order());
            bool one = scan.Unclear.Count == 1;
            lines.Add($"[!!] {scan.Unclear.Count} {(one ? "file" : "files")} not added because the system isn't clear ({types}). " +
                      $"Put {(one ? "it" : "them")} in a folder named after {(one ? "its" : "their")} system, for example ps2, gc or psp.");
        }
        foreach (var missing in scan.MissingFolders)
            lines.Add($"[!!] The ROM folder {missing} isn't there (a drive that isn't connected?): its games are left as they are.");

        return new EmulatorLibrary
        {
            Games = games,
            Lines = lines,
            RomPaths = scan.Games.Select(g => g.Path).ToHashSet(StringComparer.OrdinalIgnoreCase),
            Complete = scan.MissingFolders.Count == 0,
            Emulators = emulators,
            WithoutEmulator = without,
        };

        static string Count(int n) => n == 1 ? "1 game" : $"{n} games";
    }
}
