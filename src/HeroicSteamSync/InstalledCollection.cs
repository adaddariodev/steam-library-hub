using HeroicSteamSync.Library;
using HeroicSteamSync.Steam;

namespace HeroicSteamSync;

/// <summary>
/// Puts a game you just installed from Steam into your "Installed" collection right away, instead of at the next sync.
/// Steam keeps collections in memory while it's open and writes them back when it closes, so the file can only be
/// changed while Steam is closed: if it's open, you are asked first, and Steam is closed and started again.
/// </summary>
internal static class InstalledCollection
{
    /// <summary>The shortcut ids of the game in each Steam account on this PC that has a shortcut for it.</summary>
    internal static List<(SteamUser User, uint ShortcutId)> ShortcutsOf(SteamInstall steam, string gameId)
    {
        var found = new List<(SteamUser, uint)>();
        foreach (var user in steam.Users())
        {
            if (!File.Exists(user.ShortcutsPath)) continue;
            ShortcutsFile file;
            try { file = ShortcutsFile.Load(user.ShortcutsPath); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { continue; }
            foreach (var e in file.Entries)
                if (ManagedShortcut.IdOf(e.GetString("LaunchOptions")) == gameId)
                    found.Add((user, ShortcutsFile.ShortIdOf(e)));
        }
        return found;
    }

    /// <summary>
    /// The collections file with these shortcuts let into (installed) or kept out of (not installed) your dynamic
    /// "Installed" collections, or null when nothing changes (already right, or no such collection).
    /// </summary>
    internal static string? Updated(string collectionsJson, IReadOnlyCollection<uint> shortcutIds, bool installed, long now)
    {
        var c = Collections.Parse(collectionsJson, now);
        if (c is null) return null;
        c.SetExclusions(SyncOptions.InstalledCollectionName, installed ? Array.Empty<uint>() : shortcutIds, shortcutIds, dynamicOnly: true);
        return c.Changed ? c.ToJson() : null;
    }

    /// <summary>
    /// After an install from Steam: updates "Installed" for this game. Returns true when Steam was restarted, so the
    /// caller should ask you to press Play in Steam (a game started now wouldn't count as playing in the new Steam).
    /// </summary>
    public static bool UpdateAfterInstall(string title, string gameId, TextReader input, TextWriter output,
        Func<bool>? steamRunning = null, SteamInstall? steamInstall = null)
    {
        SteamInstall steam;
        try { steam = steamInstall ?? SteamInstall.Locate(null); }
        catch (Exception) { return false; }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var writes = new List<(SteamUser User, string Json)>();
        foreach (var group in ShortcutsOf(steam, gameId).GroupBy(x => x.User.AccountId))
        {
            var user = group.First().User;
            if (!File.Exists(user.CollectionsPath)) continue;
            try
            {
                if (Updated(File.ReadAllText(user.CollectionsPath), group.Select(x => x.ShortcutId).ToList(), installed: true, now) is { } json)
                    writes.Add((user, json));
            }
            catch (IOException) { }
        }
        if (writes.Count == 0) return false; // no "Installed" collection, or the game is already in it

        bool running = (steamRunning ?? SteamInstall.IsRunning)();
        if (running)
        {
            output.WriteLine();
            if (!Ui.AskYesNo(input, output,
                    $"Show {title} in your \"{SyncOptions.InstalledCollectionName}\" collection now? Steam closes and starts again (about 20 seconds).",
                    defaultYes: true))
            {
                output.WriteLine($"OK. {title} moves to \"{SyncOptions.InstalledCollectionName}\" at your next sync.");
                return false;
            }
            output.WriteLine("Closing Steam...");
            if (!steam.Shutdown(TimeSpan.FromSeconds(60)))
            {
                output.WriteLine($"Steam did not close, so nothing was changed. {title} moves to \"{SyncOptions.InstalledCollectionName}\" at your next sync.");
                return false;
            }
        }
        try
        {
            var backupDir = Path.Combine(SyncOptions.DefaultBackupRoot(), DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            foreach (var (user, json) in writes)
            {
                // Read again: Steam may have rewritten the file while closing.
                var fresh = Updated(File.ReadAllText(user.CollectionsPath),
                    ShortcutsOf(steam, gameId).Where(x => x.User.AccountId == user.AccountId).Select(x => x.ShortcutId).ToList(), true, now);
                if (fresh is null) continue;
                Sync.Backup(user.CollectionsPath, backupDir);
                Sync.WriteAtomic(user.CollectionsPath, System.Text.Encoding.UTF8.GetBytes(fresh));
            }
            output.WriteLine($"{title} is now in your \"{SyncOptions.InstalledCollectionName}\" collection.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"Could not update the collection ({ex.Message}). The next sync does it.");
        }
        finally
        {
            if (running)
            {
                output.WriteLine("Starting Steam again...");
                try { steam.Start(); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    output.WriteLine($"Could not start Steam again ({ex.Message}). Please start it yourself.");
                }
            }
        }
        return running;
    }
}
