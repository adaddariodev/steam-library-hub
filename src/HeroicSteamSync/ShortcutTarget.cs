using HeroicSteamSync.Heroic;

namespace HeroicSteamSync;

/// <summary>What every Epic shortcut in Steam points at.</summary>
public sealed record ShortcutTarget(string Exe, string StartDir, string LaunchPrefix)
{
    public string LaunchOptionsFor(string appName) => LaunchPrefix + $"\"heroic://launch?appName={appName}&runner=legendary\"";

    /// <summary>
    /// This tool itself ("HeroicSteamSync.exe play heroic://..."). The heroic:// link stays in the launch options,
    /// so Heroic still recognises the shortcut as its own and never adds a second one.
    /// When started as "dotnet HeroicSteamSync.dll", the shortcut runs dotnet.exe with the dll.
    /// </summary>
    public static ShortcutTarget Self()
    {
        string process = Environment.ProcessPath ?? throw new InvalidOperationException("Can't tell where this program is.");
        string toolDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        bool viaDotnet = Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        if (viaDotnet)
        {
            string dll = Path.Combine(toolDir, "HeroicSteamSync.dll");
            return new ShortcutTarget($"\"{process}\"", $"\"{toolDir}\"", $"\"{dll}\" play ");
        }
        return new ShortcutTarget($"\"{process}\"", $"\"{toolDir}\"", "play ");
    }

    /// <summary>Heroic's own "Add to Steam" format: Heroic.exe --no-gui heroic://... (no install-from-Steam).</summary>
    public static ShortcutTarget DirectHeroic(HeroicInstall heroic) => new(heroic.ShortcutExe, heroic.ShortcutStartDir, "--no-gui ");
}
