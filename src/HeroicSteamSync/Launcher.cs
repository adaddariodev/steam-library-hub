using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HeroicSteamSync.Emulation;
using HeroicSteamSync.Heroic;

namespace HeroicSteamSync;

/// <summary>
/// What a Steam shortcut runs: "HeroicSteamSync play heroic://launch?appName=...&runner=legendary" (Epic) or
/// "...&runner=gog" (GOG).
/// Installed game: starts it through Heroic and stays alive while it runs, so Steam shows it as playing.
/// Not installed: an Epic game downloads right here in the console with Heroic's own legendary.exe, then starts;
/// a GOG game is installed by Heroic, which opens and asks, while this window waits for the download to end.
/// </summary>
public static partial class Launcher
{
    public static int Play(HeroicInstall heroic, string heroicUrl)
    {
        if (HeroicInstall.GogIdFromHeroicShortcut(heroicUrl) is { } gogId) return PlayGog(heroic, gogId, heroicUrl);
        var appName = HeroicInstall.AppNameFromHeroicShortcut($"\"{heroicUrl}\"")
            ?? throw new ArgumentException($"Not a Heroic Epic or GOG link: {heroicUrl}");

        // Epic games run by Ubisoft Connect or the EA app: Heroic's legendary.exe opens that launcher signed in
        // with your Epic account ("legendary launch <game> --ubisoft/--origin"); the launcher installs and starts it.
        var info = GameInfo(heroic, appName);
        if (info?.ThirdPartyManagedApp is { } thirdParty)
            return PlayThirdParty(heroic, appName, info.Title, thirdParty);

        var installed = heroic.ReadInstalled();
        if (!installed.TryGetValue(appName, out var game))
        {
            var title = TitleFor(heroic, appName);
            Console.Title = $"Installing {title}";
            int rc = Install(heroic, appName, title);
            if (rc != 0) { Pause(); return rc; }
            installed = heroic.ReadInstalled();
            if (!installed.TryGetValue(appName, out game)) { Console.WriteLine("The game is not listed as installed after all."); Pause(); return 1; }
            if (InstalledCollection.UpdateAfterInstall(title, $"epic:{appName}", Console.In, Console.Out))
            {
                // A game started now wouldn't show as playing in the Steam that just started.
                Console.WriteLine();
                Console.WriteLine($"Press Play on {title} in Steam to start it.");
                Pause();
                return 0;
            }
            Console.WriteLine();
            Console.WriteLine("Press Enter to play now, or close this window to play later from Steam.");
            Console.ReadLine();
        }
        return LaunchAndWait(heroic, heroicUrl, game.InstallPath);
    }

    /// <summary>
    /// Ubisoft Connect (uplay://launch/&lt;id&gt;/0) and EA app (origin2://game/launch?offerIds=...) shortcuts: opens the
    /// link, which makes the launcher start the game (or offer to install it), and stays alive while the game runs.
    /// </summary>
    public static int PlayUrl(string url)
    {
        string? dir = null;
        var uplay = Regex.Match(url, "^uplay://launch/(\\d+)");
        var origin = Regex.Match(url, "^origin2://game/launch\\?offerIds=([^&]+)");
        if (uplay.Success)
        {
            var id = uplay.Groups[1].Value;
            dir = Library.UbisoftLibrary.InstallDirOf(id)
                ?? (Library.UbisoftCache.ReadOwned()?.FirstOrDefault(p => p.Id.ToString() == id) is { InstallId: > 0 } product
                    ? Library.UbisoftLibrary.InstallDirOf(product.InstallId.ToString()) : null);
            if (dir is null) url = Library.LibraryGame.UbisoftInstallUrl(id); // not installed: ask Ubisoft Connect to install it
        }
        else if (origin.Success)
        {
            var ea = new Library.EaOwned(SyncOptions.DefaultStateDir());
            var ids = Uri.UnescapeDataString(origin.Groups[1].Value);
            dir = Library.EaLibrary.InstallDirOf(ids, ea);
            // Shortcuts made by 0.7-0.8 hold an offer id, which the EA app can't start: use the game's content ids.
            if (Library.EaLibrary.ContentIdsForLink(ids, ea) is { } contentIds && contentIds != ids)
                url = Library.LibraryGame.EaUrl(contentIds);
        }
        else if (!url.StartsWith("link2ea://", StringComparison.Ordinal))
            throw new ArgumentException($"Not a Ubisoft Connect or EA app link: {url}");

        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Console.WriteLine($"Could not open {url}: {ex.Message}");
            Console.WriteLine(uplay.Success ? "Is Ubisoft Connect installed?" : "Is the EA app installed?");
            Pause();
            return 1;
        }
        if (OperatingSystem.IsWindows()) FreeConsole();
        if (dir is not null) WaitForGame(null, dir, TimeSpan.FromMinutes(3)); // launchers can take a while (updates, sign-in)
        return 0;
    }

    /// <summary>
    /// Emulator games (emulator://&lt;system&gt;/&lt;file&gt;): starts the file in the best emulator on this PC for its system,
    /// from its own folder, and stays alive until the emulator closes, so Steam shows you as playing. The emulators
    /// the last sync found are tried first; if none of them is there any more, the PC is searched again.
    /// </summary>
    public static int PlayEmulator(string link)
    {
        var parsed = EmulatorLink.Parse(link) ?? throw new ArgumentException($"Not an emulator game link: {link}");
        var system = EmulatorCatalog.System(parsed.SystemId)!;
        var rom = parsed.RomPath;
        Console.Title = Path.GetFileNameWithoutExtension(rom);
        if (!File.Exists(rom))
        {
            Console.WriteLine($"The game's file isn't there any more: {rom}");
            Console.WriteLine("If you moved or renamed it, run the sync again: it updates your emulator games in Steam.");
            Pause();
            return 1;
        }
        var stateDir = SyncOptions.DefaultStateDir();
        var command = ChooseEmulator(system, stateDir, () =>
        {
            var settings = Settings.Load(stateDir);
            Console.WriteLine($"Looking for an emulator for {system.Name}...");
            return EmulatorFinder.Find(settings.EmulatorFolders, settings.RomFolders);
        });
        if (command is null)
        {
            Console.WriteLine($"No emulator for {system.Name} was found on this PC.");
            Console.WriteLine($"{FoundEmulators.Load(stateDir).Advice(system)}, then press Play again.");
            Pause();
            return 1;
        }

        var psi = new ProcessStartInfo(command.Exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(command.Exe)! };
        foreach (var a in command.ArgumentsFor(rom)) psi.ArgumentList.Add(a);
        Process? emulator;
        try { emulator = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Console.WriteLine($"Could not start {command.Describe} ({command.Exe}): {ex.Message}");
            Pause();
            return 1;
        }
        if (OperatingSystem.IsWindows()) FreeConsole(); // nothing more to show; don't leave a window behind the game
        using (emulator) WaitForGame(emulator, Path.GetDirectoryName(command.Exe), TimeSpan.FromSeconds(30));
        return 0;
    }

    /// <summary>The emulator to start a system's games with: from the emulators the last sync found, else from a new search (then saved).</summary>
    internal static EmulatorCommand? ChooseEmulator(GameSystem system, string stateDir, Func<FoundEmulators> search)
    {
        var saved = FoundEmulators.Load(stateDir);
        if (saved.For(system) is { } known) return known;
        var fresh = search();
        if (fresh.Exes.Count == 0) return null;
        foreach (var (id, exe) in fresh.Exes) saved.Exes[id] = exe;
        saved.Save(stateDir);
        return saved.For(system);
    }

    private static int PlayThirdParty(HeroicInstall heroic, string appName, string title, string launcher)
    {
        var t = launcher.Trim().ToLowerInvariant();
        bool ea = t.Contains("origin") || t.Contains("ea app") || t == "ea"; // Heroic: "origin" / "the ea app"
        string launcherName = ea ? "the EA app" : "Ubisoft Connect";
        Console.Title = title;
        Console.WriteLine($"{title} is run by {launcherName}: opening it, signed in with your Epic account...");
        if (!File.Exists(heroic.LegendaryExe))
        {
            Console.WriteLine($"Heroic's legendary.exe was not found at {heroic.LegendaryExe}. Start the game from Heroic instead.");
            Pause();
            return 1;
        }
        var psi = new ProcessStartInfo(heroic.LegendaryExe) { UseShellExecute = false, RedirectStandardInput = true };
        foreach (var a in new[] { "launch", appName, ea ? "--origin" : "--ubisoft" }) psi.ArgumentList.Add(a);
        psi.Environment["LEGENDARY_CONFIG_PATH"] = heroic.LegendaryConfigDir;
        using (var proc = Process.Start(psi)!)
        {
            proc.StandardInput.Close();
            if (!proc.WaitForExit(120_000)) { try { proc.Kill(entireProcessTree: true); } catch { } }
            if (proc.HasExited && proc.ExitCode != 0)
            {
                Console.WriteLine($"legendary could not open {launcherName} (exit code {proc.ExitCode}). Is {launcherName} installed, " +
                                  "and are you signed in to Epic in Heroic?");
                Pause();
                return 1;
            }
        }
        if (OperatingSystem.IsWindows()) FreeConsole();
        string? dir = !ea && heroic.ReadMetadata(appName)?.UbisoftGameId is { } id ? Library.UbisoftLibrary.InstallDirOf(id) : null;
        if (dir is not null) WaitForGame(null, dir, TimeSpan.FromMinutes(3));
        return 0;
    }

    // ------------------------------------------------------------------ GOG

    /// <summary>
    /// GOG games. Installed: started through Heroic like an Epic game. Not installed: Heroic installs it (gogdl, its
    /// GOG downloader, needs Heroic around it to finish an install), so Heroic opens on its "install it?" question and
    /// this window waits until Heroic lists the game as installed. Then, as after an Epic install, it offers to put
    /// the game in "Installed" right away.
    /// </summary>
    private static int PlayGog(HeroicInstall heroic, string gogId, string heroicUrl)
    {
        if (GogInstalled(heroic).TryGetValue(gogId, out var dir)) return LaunchAndWait(heroic, heroicUrl, dir);

        var title = GogTitleFor(heroic, gogId);
        Console.Title = $"Installing {title}";
        Console.WriteLine($"{title} is not installed yet. Heroic installs GOG games: it opens now and asks whether to install it.");
        Console.WriteLine("  1. Choose Yes. (If you don't see Heroic, open it from its icon in the system tray, next to the clock.)");
        Console.WriteLine("  2. In Heroic's install window, choose the folder and press Install.");
        Console.WriteLine("  3. Heroic shows the download. Leave this window open: it notices when the game is installed.");
        Console.WriteLine();
        Console.WriteLine($"You can also close this window: your next sync then puts {title} in your \"{SyncOptions.InstalledCollectionName}\" collection.");
        if (!OpenInHeroic(heroic, heroicUrl))
        {
            Pause();
            return 1;
        }

        Console.WriteLine();
        Console.WriteLine("Waiting for Heroic to install it...");
        if (!WaitForGogInstall(() => GogInstalled(heroic).ContainsKey(gogId), IsHeroicRunning, Thread.Sleep, TimeSpan.FromSeconds(3)))
        {
            Console.WriteLine($"Heroic was closed before {title} was installed. Press Play in Steam again whenever you want to install it.");
            Pause();
            return 1;
        }
        dir = GogInstalled(heroic).GetValueOrDefault(gogId, "");
        Console.WriteLine($"{title} is installed.");
        if (InstalledCollection.UpdateAfterInstall(title, $"gog:{gogId}", Console.In, Console.Out))
        {
            Console.WriteLine();
            Console.WriteLine($"Close Heroic (also from the system tray), then press Play on {title} in Steam to start it.");
            Pause();
            return 0;
        }
        Console.WriteLine();
        Console.WriteLine("Close Heroic first (also from the system tray), so the Steam overlay and controller support attach to the game.");
        Console.WriteLine("Then press Enter to play now, or close this window to play later from Steam.");
        Console.ReadLine();
        return LaunchAndWait(heroic, heroicUrl, dir);
    }

    /// <summary>
    /// Opens Heroic on a heroic:// link, with its window (not --no-gui: Heroic doesn't start downloads then). When
    /// Heroic is already open, it first brings its window up, because Heroic leaves its window as it is for a game link.
    /// </summary>
    private static bool OpenInHeroic(HeroicInstall heroic, string heroicUrl)
    {
        try
        {
            if (IsHeroicRunning())
            {
                using (Process.Start(new ProcessStartInfo(heroic.ExePath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(heroic.ExePath)! }))
                    Thread.Sleep(1500);
            }
            var psi = new ProcessStartInfo(heroic.ExePath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(heroic.ExePath)! };
            psi.ArgumentList.Add(heroicUrl);
            Process.Start(psi)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.WriteLine($"Could not open Heroic ({heroic.ExePath}): {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Waits until <paramref name="installed"/> says yes (true), or Heroic has been closed for
    /// <paramref name="closedPolls"/> checks in a row without the game being installed (false).
    /// </summary>
    internal static bool WaitForGogInstall(Func<bool> installed, Func<bool> heroicRunning, Action<TimeSpan> sleep, TimeSpan poll,
        int closedPolls = 5)
    {
        int closed = 0;
        while (true)
        {
            if (installed()) return true;
            if (heroicRunning()) closed = 0;
            else if (++closed >= closedPolls) return installed();
            sleep(poll);
        }
    }

    /// <summary>Heroic's installed GOG games; empty while the file can't be read (Heroic may be writing it).</summary>
    private static Dictionary<string, string> GogInstalled(HeroicInstall heroic)
    {
        try { return heroic.ReadGogInstalled(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(StringComparer.Ordinal); }
    }

    private static string GogTitleFor(HeroicInstall heroic, string gogId)
    {
        try { return heroic.ReadGogLibrary().FirstOrDefault(g => g.AppName == gogId)?.Title ?? gogId; }
        catch (Exception) { return gogId; }
    }

    private static EpicGame? GameInfo(HeroicInstall heroic, string appName)
    {
        try { return heroic.ReadLibrary().FirstOrDefault(g => g.AppName == appName); }
        catch (Exception) { return null; }
    }

    // ------------------------------------------------------------------ launch

    private static int LaunchAndWait(HeroicInstall heroic, string heroicUrl, string installPath)
    {
        if (IsHeroicRunning())
        {
            Console.WriteLine("Heroic is already open: the game will start from that window, so the Steam overlay");
            Console.WriteLine("and controller support won't attach. Close Heroic before pressing Play to avoid this.");
            Thread.Sleep(3000);
        }

        var psi = new ProcessStartInfo(heroic.ExePath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(heroic.ExePath)! };
        psi.ArgumentList.Add("--no-gui");
        psi.ArgumentList.Add(heroicUrl);
        using var heroicProcess = Process.Start(psi);
        if (OperatingSystem.IsWindows()) FreeConsole(); // nothing more to show; don't leave a window behind the game

        // Heroic stays alive until the game ends when it was started by us. If it was already open, this
        // process quits at once and the running window starts the game, so we also watch for processes
        // running from the game's folder (the way Playnite tracks Epic games).
        WaitForGame(heroicProcess, installPath, TimeSpan.FromSeconds(90));
        return 0;
    }

    /// <summary>
    /// Returns when the game has closed: no process runs from its folder any more (and the helper process, if any,
    /// has ended). Gives up when the game hasn't appeared within <paramref name="appearTimeout"/>.
    /// </summary>
    private static void WaitForGame(Process? helper, string? installPath, TimeSpan appearTimeout)
    {
        var started = DateTime.UtcNow;
        bool seenGame = false;
        int emptyPolls = 0;
        while (true)
        {
            Thread.Sleep(2000);
            bool helperAlive = helper is { HasExited: false };
            bool gameAlive = !string.IsNullOrEmpty(installPath) && AnyProcessUnder(installPath);
            if (gameAlive) { seenGame = true; emptyPolls = 0; continue; }
            if (helperAlive) continue;
            if (seenGame) { if (++emptyPolls >= 3) break; continue; }            // game closed
            if (DateTime.UtcNow - started > appearTimeout) break;               // game never appeared
        }
    }

    private static bool IsHeroicRunning() => Process.GetProcessesByName("Heroic").Length > 0;

    private static bool AnyProcessUnder(string folder)
    {
        string prefix = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                var path = ImagePath(p);
                if (path is not null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    private static string? ImagePath(Process p)
    {
        if (!OperatingSystem.IsWindows())
        {
            try { return p.MainModule?.FileName; } catch { return null; }
        }
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, p.Id);
        if (h == IntPtr.Zero) return null;
        try
        {
            var buf = new char[1024];
            int size = buf.Length;
            return QueryFullProcessImageNameW(h, 0, buf, ref size) ? new string(buf, 0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    // ------------------------------------------------------------------ install

    private static int Install(HeroicInstall heroic, string appName, string title)
    {
        Console.WriteLine($"{title} is not installed yet.");
        Console.WriteLine();

        if (!File.Exists(heroic.LegendaryExe))
        {
            Console.WriteLine($"Heroic's legendary.exe was not found at {heroic.LegendaryExe}. Install it from Heroic instead.");
            return 1;
        }
        if (!File.Exists(Path.Combine(heroic.LegendaryConfigDir, "user.json")))
        {
            Console.WriteLine("You are not signed in to Epic in Heroic. Open Heroic, sign in, and press Play again.");
            return 1;
        }
        if (IsHeroicRunning())
            Console.WriteLine("Note: Heroic is open. Downloading here is fine; Heroic will show the game as installed after you restart it.\n");

        var (download, disk) = Sizes(heroic, appName);
        if (disk > 0) Console.WriteLine($"Download: {Gib(download)}   Size on disk: {Gib(disk)}");

        string? basePath = ChooseInstallFolder(title, heroic.DefaultInstallPath(), disk, FolderPicker.Pick,
            Console.In, Console.Out, FreeSpace);
        if (basePath is null)
        {
            Console.WriteLine("Installation cancelled. Press Play in Steam again whenever you want to install it.");
            return 1;
        }

        Console.WriteLine($"\nDownloading {title} into {basePath}. Press Ctrl+C to stop; pressing Play again resumes.\n");
        var result = RunLegendaryInstall(heroic, appName, basePath);
        Console.WriteLine();
        if (!result.Ok)
        {
            Console.WriteLine($"Installation did not finish: {result.Reason}");
            Console.WriteLine("Press Play in Steam again to resume, or install it from Heroic.");
            return 1;
        }

        Console.WriteLine($"{title} is installed.");
        RunPrerequisite(heroic, appName);
        return 0;
    }

    /// <summary>
    /// Asks where to install: first in the Windows folder window (Heroic's folder is already selected), then, if
    /// you close it, in the console. Returns null when you cancel. The game gets its own folder inside the one chosen.
    /// </summary>
    internal static string? ChooseInstallFolder(string title, string defaultBase, long disk,
        Func<string, string, string?> pick, TextReader input, TextWriter output, Func<string, long> freeSpace)
    {
        output.WriteLine("Where do you want to install it? The game gets its own folder inside the one you choose.");
        bool browse = true;
        while (true)
        {
            string? chosen = null;
            if (browse)
            {
                output.WriteLine("A folder window is open (if you don't see it, look behind this window or in the taskbar).");
                chosen = pick($"Choose where to install {title}. Heroic's folder is selected; pick another one or press OK.", defaultBase);
                browse = false;
                if (chosen is null) output.WriteLine("No folder chosen in the window.");
            }
            if (chosen is null)
            {
                output.Write($"Press Enter to install into {defaultBase}, B to open the folder window again, type a folder, or Q to cancel: ");
                var answer = input.ReadLine();
                if (answer is null) return null; // console closed
                answer = answer.Trim().Trim('"');
                if (answer.Equals("q", StringComparison.OrdinalIgnoreCase)) return null;
                if (answer.Equals("b", StringComparison.OrdinalIgnoreCase)) { browse = true; continue; }
                chosen = answer.Length == 0 ? defaultBase : answer;
            }
            if (!Path.IsPathFullyQualified(chosen)) { output.WriteLine("Please give a full path, e.g. D:\\Games"); continue; }
            try { Directory.CreateDirectory(chosen); }
            catch (Exception ex) { output.WriteLine($"Can't use that folder: {ex.Message}"); continue; }
            long free = freeSpace(chosen);
            if (disk > 0 && free >= 0 && free < disk)
            {
                output.WriteLine($"Not enough space in {chosen}: {Gib(free)} free, {Gib(disk)} needed.");
                continue;
            }
            output.WriteLine($"Install folder: {chosen}");
            return chosen;
        }
    }

    private sealed record InstallResult(bool Ok, string Reason);

    private static InstallResult RunLegendaryInstall(HeroicInstall heroic, string appName, string basePath)
    {
        var psi = new ProcessStartInfo(heroic.LegendaryExe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true, // closed right away: legendary must never wait for an answer
        };
        // Same arguments Heroic uses (games.ts): no DLC prompt, no selective-download prompt.
        foreach (var a in new[] { "install", appName, "-y", "--platform", "Windows", "--base-path", basePath, "--skip-dlcs", "--skip-sdl" })
            psi.ArgumentList.Add(a);
        psi.Environment["LEGENDARY_CONFIG_PATH"] = heroic.LegendaryConfigDir;
        psi.Environment["PYTHONUNBUFFERED"] = "1";

        using var proc = Process.Start(psi)!;
        proc.StandardInput.Close();

        var log = new StringBuilder();
        var progress = new ProgressView();
        void OnLine(string? line)
        {
            if (line is null) return;
            lock (log) { log.AppendLine(line); progress.Feed(line); }
        }
        proc.OutputDataReceived += (_, e) => OnLine(e.Data);
        proc.ErrorDataReceived += (_, e) => OnLine(e.Data);
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        bool cancelled = false;
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true; cancelled = true;
            try { proc.Kill(entireProcessTree: true); } catch { }
        };
        Console.CancelKeyPress += onCancel;
        try
        {
            // legendary retries failed chunks forever; stop if nothing has moved for 10 minutes.
            while (!proc.WaitForExit(1000))
            {
                if (DateTime.UtcNow - progress.LastChange > TimeSpan.FromMinutes(10))
                {
                    try { proc.Kill(entireProcessTree: true); } catch { }
                    progress.Done();
                    return new InstallResult(false, "no download progress for 10 minutes (network problem?)");
                }
            }
            proc.WaitForExit();
        }
        finally { Console.CancelKeyPress -= onCancel; }
        progress.Done();

        string text = log.ToString();
        if (cancelled) return new InstallResult(false, "stopped by you");
        // legendary exits with 0 on many failures, so check its output and files too (see the verification report).
        if (proc.ExitCode != 0) return new InstallResult(false, LastError(text) ?? $"legendary exited with code {proc.ExitCode}");
        foreach (var bad in new[] { "CRITICAL:", "Traceback", "Installation failed after", "third-party store", "Failed to acquire installed data lock" })
            if (text.Contains(bad, StringComparison.Ordinal)) return new InstallResult(false, LastError(text) ?? bad);
        if (!text.Contains("Finished installation process") && !text.Contains("Download size is 0"))
            return new InstallResult(false, LastError(text) ?? "legendary did not report a finished installation");
        if (File.Exists(Path.Combine(heroic.LegendaryConfigDir, "tmp", $"{appName}.resume")))
            return new InstallResult(false, "the download left unfinished files behind");
        if (!heroic.ReadInstalled().ContainsKey(appName))
            return new InstallResult(false, "the game is missing from legendary's installed list");
        return new InstallResult(true, "");
    }

    private static string? LastError(string log) =>
        log.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Contains("ERROR:") || l.Contains("CRITICAL:") || l.Contains("Error"));

    /// <summary>Runs the game's listed prerequisite (VC++ etc.), which legendary skips with -y and Heroic skips on Windows.</summary>
    private static void RunPrerequisite(HeroicInstall heroic, string appName)
    {
        if (!heroic.ReadInstalled().TryGetValue(appName, out var game) || game.PrereqInfo is not { } info) return;
        if (info.TryGetProperty("installed", out var done) && done.ValueKind == JsonValueKind.True) return;
        string? rel = info.TryGetProperty("path", out var p) ? p.GetString() : null;
        if (string.IsNullOrWhiteSpace(rel)) return;
        string name = info.TryGetProperty("name", out var n) ? n.GetString() ?? "prerequisites" : "prerequisites";
        string args = info.TryGetProperty("args", out var a) ? a.GetString() ?? "" : "";
        string exe = Path.Combine(game.InstallPath, rel);
        if (!File.Exists(exe)) return;

        Console.Write($"\nThis game needs {name}. Install it now? Windows may ask for permission. [Y/n]: ");
        var answer = Console.ReadLine();
        if (answer is not null && answer.Trim().StartsWith("n", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(exe, args)
            { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
            proc?.WaitForExit();
        }
        catch (Exception ex) { Console.WriteLine($"Could not run {name}: {ex.Message}"); }
    }

    private static (long Download, long Disk) Sizes(HeroicInstall heroic, string appName)
    {
        try
        {
            var psi = new ProcessStartInfo(heroic.LegendaryExe)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            foreach (var x in new[] { "info", appName, "--json", "--platform", "Windows" }) psi.ArgumentList.Add(x);
            psi.Environment["LEGENDARY_CONFIG_PATH"] = heroic.LegendaryConfigDir;
            using var proc = Process.Start(psi)!;
            proc.StandardInput.Close();
            var errTask = proc.StandardError.ReadToEndAsync();
            var json = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(60_000);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("manifest", out var m) && m.ValueKind == JsonValueKind.Object)
                return (Long(m, "download_size"), Long(m, "disk_size"));
        }
        catch (Exception) { }
        return (0, 0);

        static long Long(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : 0;
    }

    private static string TitleFor(HeroicInstall heroic, string appName)
    {
        try { return heroic.ReadLibrary().FirstOrDefault(g => g.AppName == appName)?.Title ?? appName; }
        catch (Exception) { return appName; }
    }

    private static long FreeSpace(string path)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace; } catch { return -1; }
    }

    private static string Gib(long bytes) => $"{bytes / 1024d / 1024 / 1024:0.00} GB";

    private static void Pause()
    {
        Console.WriteLine("\nPress Enter to close.");
        Console.ReadLine();
    }

    /// <summary>Turns legendary's progress log lines into one updating status line.</summary>
    private sealed partial class ProgressView
    {
        private double _percent;
        private string _eta = "--:--:--";
        private double _downloadedMiB;
        private double _speed;
        private bool _drawn;
        public DateTime LastChange { get; private set; } = DateTime.UtcNow;

        public void Feed(string line)
        {
            Match m;
            if ((m = ProgressRx().Match(line)).Success)
            {
                double p = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (p != _percent) LastChange = DateTime.UtcNow;
                _percent = p; _eta = m.Groups[2].Value;
            }
            else if ((m = DownloadedRx().Match(line)).Success)
            {
                double d = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (d != _downloadedMiB) LastChange = DateTime.UtcNow;
                _downloadedMiB = d;
            }
            else if ((m = SpeedRx().Match(line)).Success)
                _speed = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            else
            {
                if (line.Contains("[DLManager]") || string.IsNullOrWhiteSpace(line)) return; // other download-manager chatter
                if (_drawn) { Console.WriteLine(); _drawn = false; }
                Console.WriteLine(line);
                return;
            }
            Draw();
        }

        private void Draw()
        {
            int width = 30, filled = (int)Math.Round(_percent / 100 * width);
            string bar = new string('#', filled) + new string('-', width - filled);
            string text = $"\r[{bar}] {_percent,6:0.0}%  {_downloadedMiB / 1024:0.00} GB  {_speed,6:0.0} MB/s  ETA {_eta}   ";
            Console.Write(text);
            _drawn = true;
        }

        public void Done() { if (_drawn) Console.WriteLine(); _drawn = false; }

        [GeneratedRegex(@"= Progress: ([\d.]+)% \(\d+/\d+\), Running for [\d:]+, ETA: ([\d:]+)")]
        private static partial Regex ProgressRx();
        [GeneratedRegex(@" - Downloaded: ([\d.]+) MiB")]
        private static partial Regex DownloadedRx();
        [GeneratedRegex(@" \+ Download\s+- ([\d.]+) MiB/s")]
        private static partial Regex SpeedRx();
    }

    // ------------------------------------------------------------------ Win32

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageNameW(IntPtr process, uint flags, [Out] char[] name, ref int size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
