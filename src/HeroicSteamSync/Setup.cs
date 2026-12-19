using System.Diagnostics;
using System.Runtime.Versioning;
using HeroicSteamSync.Heroic;
using HeroicSteamSync.Library;
using Microsoft.Win32;

namespace HeroicSteamSync;

/// <summary>Where a launcher stands on this PC.</summary>
public enum LauncherState
{
    /// <summary>Not installed: its games can't be found or started.</summary>
    Missing,
    /// <summary>Installed, but its library was never loaded on this PC (never signed in, or never opened).</summary>
    NoLibrary,
    Ready,
}

/// <summary>
/// What one launcher needs, for the setup check before a sync. <see cref="Label"/> names it in the check's lines
/// (Heroic is checked once for Epic and once for GOG); null = <see cref="Name"/>.
/// </summary>
public sealed record LauncherNeeds(GameSource Source, string Name, string WingetId, string DownloadPage, string ForWhat, string[] SignInSteps,
    string? Label = null)
{
    public string Shown => Label ?? Name;
}

/// <summary>
/// Checks, before a sync, that the launchers picked in the menu are installed and have loaded your library, and
/// offers to install (with winget, Windows' own package manager) or open what's missing.
/// </summary>
public static class Setup
{
    public static readonly IReadOnlyDictionary<GameSource, LauncherNeeds> Needs = new Dictionary<GameSource, LauncherNeeds>
    {
        [GameSource.Epic] = new(GameSource.Epic, "Heroic Games Launcher", "HeroicGamesLauncher.HeroicGamesLauncher",
            "https://heroicgameslauncher.com", "your Epic games (it replaces the Epic Games Launcher)",
            new[] { "In Heroic, click \"Log in\", then \"Epic Games\", and sign in.", "Wait until your games appear in Heroic's Library.", "Close Heroic (also from the system tray, next to the clock)." }),
        [GameSource.Gog] = new(GameSource.Gog, "Heroic Games Launcher", "HeroicGamesLauncher.HeroicGamesLauncher",
            "https://heroicgameslauncher.com", "your GOG games (you don't need GOG Galaxy)",
            new[] { "In Heroic, click \"Log in\", then \"GOG\", and sign in.", "Wait until your GOG games appear in Heroic's Library.", "Close Heroic (also from the system tray, next to the clock)." },
            Label: "Heroic Games Launcher (GOG)"),
        [GameSource.Ubisoft] = new(GameSource.Ubisoft, "Ubisoft Connect", "Ubisoft.Connect",
            "https://ubisoftconnect.com", "your Ubisoft games",
            new[] { "Sign in to Ubisoft Connect.", "Wait until it has finished loading." }),
        [GameSource.EA] = new(GameSource.EA, "EA app", "ElectronicArts.EADesktop",
            "https://www.ea.com/ea-app", "your EA games",
            new[] { "Sign in to the EA app.", "Open \"Library\" and wait until your games appear." }),
    };

    public static string StateText(LauncherState s, GameSource source) => s switch
    {
        LauncherState.Ready => "ready",
        LauncherState.Missing => "not installed",
        _ => source switch
        {
            GameSource.Epic => "installed, but not signed in to Epic Games yet",
            GameSource.Gog => "installed, but not signed in to GOG yet",
            _ => "installed, but your library hasn't been loaded on this PC yet",
        },
    };

    /// <summary>
    /// Shows the state of each picked launcher. When <paramref name="input"/> is given (a sync started by hand), offers
    /// to install or open what's missing, and returns the launchers that can be synced. Without it, only reports.
    /// </summary>
    public static HashSet<GameSource> Ensure(IReadOnlySet<GameSource> picked, Func<GameSource, LauncherState> check,
        Func<LauncherNeeds, bool> install, Action<GameSource> open, TextReader? input, TextWriter output)
    {
        var ready = new HashSet<GameSource>();
        var notInstalled = new HashSet<string>(StringComparer.Ordinal); // programs you said no to (Heroic serves Epic and GOG)
        Ui.Section(output, "Checking your launchers");
        foreach (var source in new[] { GameSource.Epic, GameSource.Gog, GameSource.Ubisoft, GameSource.EA }.Where(picked.Contains))
        {
            var need = Needs[source];
            var state = check(source);
            if (state == LauncherState.Ready) { Ui.Ok(output, $"{need.Shown}: ready"); ready.Add(source); continue; }

            Ui.Warn(output, $"{need.Shown}: {StateText(state, source)}. It's needed for {need.ForWhat}.");
            if (input is null)
            {
                if (state == LauncherState.NoLibrary && !HeroicLibrary(source)) ready.Add(source); // its installed games can still be found
                continue;
            }

            if (state == LauncherState.Missing)
            {
                if (notInstalled.Contains(need.WingetId)) { Skipped(output, need); continue; }
                if (!Ui.AskYesNo(input, output, $"Install {need.Name} now?", true)) { notInstalled.Add(need.WingetId); Skipped(output, need); continue; }
                if (!install(need))
                {
                    output.WriteLine($"    Install it from {need.DownloadPage} (the page is opening in your browser),");
                    Ui.Pause(input, output, "then press Enter to go on.");
                }
                state = check(source);
                if (state == LauncherState.Missing)
                {
                    notInstalled.Add(need.WingetId);
                    Ui.Warn(output, $"{need.Name} still isn't installed.");
                    Skipped(output, need);
                    continue;
                }
                Ui.Ok(output, $"{need.Name} is installed.");
            }
            if (state == LauncherState.NoLibrary)
            {
                string signIn = source switch { GameSource.Epic => " to Epic Games", GameSource.Gog => " to GOG", _ => "" };
                if (Ui.AskYesNo(input, output, $"Open {need.Name} so you can sign in{signIn}?", true))
                {
                    open(source);
                    output.WriteLine();
                    for (int i = 0; i < need.SignInSteps.Length; i++) output.WriteLine($"    {i + 1}. {need.SignInSteps[i]}");
                    Ui.Pause(input, output, "Press Enter when you're done.");
                    state = check(source);
                }
            }
            if (state == LauncherState.Ready) { Ui.Ok(output, $"{need.Shown}: ready"); ready.Add(source); }
            else if (HeroicLibrary(source))
            {
                Ui.Warn(output, $"Heroic still has no {(source == GameSource.Gog ? "GOG" : "Epic")} library.");
                Skipped(output, need);
            }
            else
            {
                Ui.Warn(output, $"{need.Name}'s library still isn't there: only the {need.Name} games installed on this PC are added.");
                ready.Add(source);
            }
        }
        return ready;
    }

    /// <summary>Epic and GOG games come only from Heroic's library: without it there is nothing to sync.</summary>
    private static bool HeroicLibrary(GameSource source) => source is GameSource.Epic or GameSource.Gog;

    private static void Skipped(TextWriter output, LauncherNeeds need) =>
        output.WriteLine($"    Skipping {need.ForWhat.Split(" (")[0]} this time. Run the sync again once {need.Name} is set up.");

    // ------------------------------------------------------------------ this PC

    /// <summary>The real check on this PC.</summary>
    public static LauncherState Check(GameSource source, string? heroicExe, string? heroicData, string stateDir)
    {
        if (!OperatingSystem.IsWindows()) return LauncherState.Ready; // nothing to check outside Windows
        switch (source)
        {
            case GameSource.Epic or GameSource.Gog:
                HeroicInstall heroic;
                try { heroic = HeroicInstall.Locate(heroicExe, heroicData); }
                catch (FileNotFoundException) { return LauncherState.Missing; }
                try
                {
                    bool any = source == GameSource.Epic
                        ? File.Exists(heroic.LibraryCachePath) && heroic.ReadLibrary().Count > 0
                        : File.Exists(heroic.GogLibraryPath) && heroic.ReadGogLibrary().Any(g => !g.IsDlc);
                    return any ? LauncherState.Ready : LauncherState.NoLibrary;
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException) { return LauncherState.NoLibrary; }
            case GameSource.Ubisoft:
                if (ProtocolExe("uplay") is null) return LauncherState.Missing;
                var ownership = Path.Combine(LocalAppData, "Ubisoft Game Launcher", "cache", "ownership");
                return Directory.Exists(ownership) && Directory.EnumerateFiles(ownership, "*.vdat").Any() ? LauncherState.Ready : LauncherState.NoLibrary;
            default:
                if (ProtocolExe("origin2") is null) return LauncherState.Missing;
                var log = Path.Combine(LocalAppData, "Electronic Arts", "EA Desktop", "Logs", "EADesktop.log");
                return File.Exists(log) || File.Exists(Path.Combine(stateDir, "ea-library.json")) ? LauncherState.Ready : LauncherState.NoLibrary;
        }
    }

    /// <summary>Installs with winget, which shows its own progress. False when winget isn't there or the install failed.</summary>
    public static bool InstallWithWinget(LauncherNeeds need)
    {
        Console.WriteLine($"    Installing {need.Name} with winget (Windows may ask for permission)...");
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget", $"install --id {need.WingetId} --exact --source winget")
            {
                UseShellExecute = false,
            });
            if (p is null) return OpenPage(need);
            p.WaitForExit();
            if (p.ExitCode == 0) return true;
            Ui.Warn(Console.Out, $"winget could not install {need.Name} (code {p.ExitCode}).");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Ui.Warn(Console.Out, "winget isn't available on this PC.");
        }
        return OpenPage(need);
    }

    private static bool OpenPage(LauncherNeeds need)
    {
        try { Process.Start(new ProcessStartInfo(need.DownloadPage) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
        return false;
    }

    /// <summary>Starts the launcher so you can sign in.</summary>
    public static void Open(GameSource source, string? heroicExe, string? heroicData)
    {
        string? exe = null;
        if (source is GameSource.Epic or GameSource.Gog)
        {
            try { exe = HeroicInstall.Locate(heroicExe, heroicData).ExePath; } catch (FileNotFoundException) { }
        }
        else if (OperatingSystem.IsWindows()) exe = ProtocolExe(source == GameSource.Ubisoft ? "uplay" : "origin2");
        if (exe is null) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { Ui.Warn(Console.Out, $"Could not open {exe}: {ex.Message}"); }
    }

    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>The program registered for a link type (uplay://, origin2://), when it exists.</summary>
    [SupportedOSPlatform("windows")]
    internal static string? ProtocolExe(string scheme)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey($@"{scheme}\shell\open\command");
            return key?.GetValue(null) is string command && ExeOf(command) is { } exe && File.Exists(exe) ? exe : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>The program of a registry command line: "C:\x\a.exe" "%1" → C:\x\a.exe; C:\x\a.exe %1 → C:\x\a.exe.</summary>
    internal static string? ExeOf(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : null;
        }
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? command[..(exe + 4)] : null;
    }
}

/// <summary>Console layout: section titles, OK / warning / error lines, and yes/no questions.</summary>
public static class Ui
{
    private static bool Colored(TextWriter w) => ReferenceEquals(w, Console.Out) || ReferenceEquals(w, Console.Error) ? !Console.IsOutputRedirected : false;

    private static void Line(TextWriter w, ConsoleColor color, string mark, string text)
    {
        if (!Colored(w)) { w.WriteLine($"  {mark} {text}"); return; }
        w.Write("  ");
        Console.ForegroundColor = color;
        w.Write(mark);
        Console.ResetColor();
        w.WriteLine($" {text}");
    }

    public static void Section(TextWriter w, string title)
    {
        w.WriteLine();
        if (Colored(w)) Console.ForegroundColor = ConsoleColor.Cyan;
        w.WriteLine(title);
        w.WriteLine(new string('-', title.Length));
        if (Colored(w)) Console.ResetColor();
    }

    public static void Section(string title) => Section(Console.Out, title);
    public static void Ok(TextWriter w, string text) => Line(w, ConsoleColor.Green, "[OK]", text);
    public static void Ok(string text) => Ok(Console.Out, text);
    public static void Warn(TextWriter w, string text) => Line(w, ConsoleColor.Yellow, "[!!]", text);
    public static void Warn(string text) => Warn(Console.Out, text);
    public static void Error(string text) => Line(Console.Error, ConsoleColor.Red, "[XX]", text);
    public static void Info(string text) => Console.WriteLine($"       {text}");

    /// <summary>Asks a yes/no question; Enter takes the default.</summary>
    public static bool AskYesNo(TextReader input, TextWriter output, string question, bool defaultYes)
    {
        while (true)
        {
            output.Write($"    {question} {(defaultYes ? "[Y/n]" : "[y/N]")}: ");
            var line = input.ReadLine();
            if (line is null) { output.WriteLine(); return defaultYes; }
            switch (line.Trim().ToLowerInvariant())
            {
                case "": return defaultYes;
                case "y" or "yes" or "s" or "si" or "sì": return true;
                case "n" or "no": return false;
            }
            output.WriteLine("    Please type Y (yes) or N (no).");
        }
    }

    public static void Pause(TextReader input, TextWriter output, string text)
    {
        output.Write($"    {text} ");
        if (input.ReadLine() is null) output.WriteLine();
    }
}
