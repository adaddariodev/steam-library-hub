# Troubleshooting and known limits

[← Back to the README](../README.md)

## Troubleshooting

| Problem | What to do |
|---|---|
| `Heroic's Epic library cache was not found` | Open Heroic, sign in to Epic, wait for the library, close Heroic, sync again |
| `GOG library (Heroic): not found` | Open Heroic, Log in → GOG, wait until your GOG games show, close Heroic, sync again |
| `Heroic.exe not found` | Pass `--heroic-exe "C:\Program Files\Heroic\Heroic.exe"` (your path) |
| `Steam is running...` (exit code 2) | Close Steam, or run without `--no-restart-steam` |
| Nothing seems to change | Read `%LOCALAPPDATA%\HeroicSteamSync\last-sync.log`: it has the output of the last sync |
| A game sold on Steam has a "Steam Store search" note instead of its store page | Its title in the launcher differs from the one on Steam, so the exact-title lookup missed it. The search link still finds it in one click |
| `Several Steam users found` | Add `--user <folder name under Steam\userdata>` |
| New Epic or GOG games are missing | Open Heroic so its library refreshes, close it, sync again |
| A GOG game installed with GOG Galaxy shows as not installed | Heroic doesn't know it: in Heroic, open the game, choose Import game and its folder, then sync |
| Play on a GOG game opens Heroic but no install question appears | Heroic was open in the system tray: open its window from the tray icon. Or close Heroic and press Play again |
| The GOG console says `Heroic was closed before ... was installed` | Press Play again, or install the game from Heroic and sync afterwards |
| A game installed from Steam is missing from *Installed* | Run the sync (Steam can't be edited while it runs) |
| `No dynamic collection named "Installed"` | Create it in Steam: Collections → New dynamic collection, filter Installed, name `Installed`; sync again |
| Play opens Heroic's window, or no overlay/controller in game | Heroic was already open: close it (also from the tray) and press Play again |
| `You are not signed in to Epic in Heroic` | Sign in again in Heroic (Epic sessions expire), close it, press Play |
| `Installation did not finish: ...` | Read the reason; press Play to resume. If it keeps failing, install from Heroic |
| Shortcuts stopped working after moving or deleting the exe | Put the exe back, or run the sync from its new location |
| A collection is empty after a sync | Check the log, then open an issue |
| SmartScreen blocks the exe | More info → Run anyway (the exe isn't code-signed) |
| An Epic copy is added although you own the game on Steam | Without a Steam Web API key only the Steam games installed or played on this PC are known; add a key ([how](user-guide.md#1-only-games-you-dont-have-on-steam)) |
| A Ubisoft Connect or EA app game is missing | Open that launcher, sign in, wait until your whole library shows, then sync. With `--one-copy` (menu choice 1) games you have on Steam are skipped; the log says so |
| A refunded EA game is still added | Delete `%LOCALAPPDATA%\HeroicSteamSync\ea-library.json`, open the EA app, then sync |
| Play on a Ubisoft Connect / EA app game does nothing | Make sure that launcher is installed and you're signed in to it |
| `--one-copy` removed a shortcut you wanted | Run with `--all-copies` (or answer 2), or restore it from the backup |
| You want Steam back as it was, without the tool's games | Run `HeroicSteamSync.exe restore` (or type R in the menu); [what it removes](user-guide.md#removing-everything-steam-as-it-was) |
| You want the games back after a restore | Run the sync again, or put back the files from the backup zip in Documents ("How to undo.txt" inside) |

---

## Known limits

- **Windows only.**
- **Steam's built-in "installed" state can't be changed** for non-Steam games; your `Installed` collection and the
  Epic collections are kept accurate instead.
- **No Steam hours or achievements** for Epic, GOG, Ubisoft and EA games on your Steam profile.
- **Heroic must be closed** when you press Play, for overlay and controller support.
- **Installing from Steam skips DLC** and optional components for Epic games; use Heroic for those. GOG games
  are installed by Heroic's own install window, which offers DLC.
- **GOG through Heroic only:** games installed by GOG Galaxy count as not installed until you import them in Heroic.
- **Ubisoft Connect and EA app:** their games still need their launcher to run. The list of owned games comes from files those
  launchers write for themselves, so an update of theirs can break it until this tool follows. Starting the install
  of a not-installed game (`uplay://install`, `origin2://` with `autoDownload=1`) has not been tested yet.
- **"Games you have on Steam"** without a Steam Web API key covers only the games installed or played on this PC.
- **Same game, different titles:** copies are matched by Steam version or exact title (letters and digits); a game
  sold under different names and not on Steam may be kept twice.
- **Epic and GOG sign-in, updates and cloud saves** are Heroic's: when a game starts, Heroic's settings decide.
- Steam's collections file format, the `heroic://` link and Heroic's GOG files (`store_cache\gog_library.json`,
  `gog_store\installed.json`) are not documented by Valve or Heroic; a future Steam or Heroic update could require
  changes here.
- Tested against real Steam files and a simulated Legendary; real downloads depend on Epic and Legendary
  behaving as in Legendary 0.21.x (the version Heroic ships at the time of writing).
