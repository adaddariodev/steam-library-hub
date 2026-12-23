# How it works

[← Back to the README](../README.md)

- [Overview](#overview)
- [The sync, step by step](#the-sync-step-by-step)
- [What a shortcut contains](#what-a-shortcut-contains)
- [How an install is checked](#how-an-install-is-checked)
- [Source layout](#source-layout)
- [What it changes on your PC, and how to undo it](#what-it-changes-on-your-pc-and-how-to-undo-it)

## Overview

```text
 Heroic (signed in to Epic and/or GOG)              Steam
 ├─ store_cache\legendary_library.json  ──┐   ┌──>  userdata\<id>\config\shortcuts.vdf      (games)
 ├─ store_cache\gog_library.json  ────────┤   ├──>  userdata\<id>\config\grid\              (images)
 ├─ gog_store\installed.json  ────────────┤   │
 └─ legendaryConfig\legendary\            │   │
    ├─ installed.json  ───────────────────┼───┤
    └─ user.json (Epic sign-in)           │   └──>  userdata\<id>\config\cloudstorage\
                                          │          cloud-storage-namespace-1.json         (collections)
                              SteamLibraryHub.exe sync

 Steam "Play"  ──>  SteamLibraryHub.exe play heroic://launch?appName=<id>&runner=legendary
                      ├─ installed?  yes ──> Heroic.exe --no-gui <link>  (waits until the game ends)
                      └─             no  ──> Heroic's legendary.exe install ... (console) ──> then play

 Steam "Play"  ──>  SteamLibraryHub.exe play heroic://launch?appName=<GOG id>&runner=gog
                      ├─ installed?  yes ──> Heroic.exe --no-gui <link>  (waits until the game ends)
                      └─             no  ──> Heroic.exe <link> (Heroic asks and installs; the console waits)

 Steam "Play"  ──>  SteamLibraryHub.exe play emulator://<system>/<game file>
                      └─ the emulator found for that system (emulators.json), for example
                         retroarch.exe -L cores\snes9x_libretro.dll <game file>  (waits until it closes)
```

## The sync, step by step

1. **Find Heroic and its data.** Heroic.exe comes from the installed-programs list in the registry or the usual
   folders; its data from `%APPDATA%\heroic`.
2. **Read the Epic library** from Heroic's cache, `store_cache\legendary_library.json`: app id, title, DLC flag,
   third-party store, and image links for every item.
3. **Read what's installed** from `legendaryConfig\legendary\installed.json`. Heroic's cache only changes when
   Heroic refreshes; this file changes as soon as a game is installed.
4. **Read the GOG library** (when GOG is picked) from Heroic's `store_cache\gog_library.json` (`games`: GOG id,
   title, DLC flag, image links) and the installed GOG games from `gog_store\installed.json` (`installed`: GOG id
   and folder). DLC and Heroic's `gog-redist` entry (Galaxy runtimes) are left out.

   **Emulator games**, when they are on: the ROM folders are scanned (system from the folder name, the file type or
   the file's header; one entry per multi-disc game) and the emulators are looked for on this PC
   ([details](user-guide.md#emulator-games)). Each game whose system has an emulator becomes a game to sync.
5. **Find Steam and the user.** The Steam folder comes from the registry. The user is the only folder under
   `userdata`, or the account marked `MostRecent` in `config\loginusers.vdf`.
6. **Read `shortcuts.vdf`.** This is Steam's binary KeyValues file of non-Steam games. The parser keeps every field
   and their order, so entries the tool doesn't change are written back byte-for-byte. Unknown value types stop
   the sync rather than risk damaging the file.
7. **Plan:**
   - take only the launchers picked in the menu;
   - skip DLC (they're installed with their game) and apps (Epic's *software* category, e.g. Discord);
   - skip games already in Steam through the Epic launcher, Ubisoft Connect or GOG Galaxy (for example added by
     BoilR or Playnite), or through a shortcut that points into the game's folder;
   - with "only games I don't have on Steam": skip games you have on Steam and keep one copy of each game
     ([details](user-guide.md#1-only-games-you-dont-have-on-steam));
   - recognise games already added by this tool or by Heroic's "Add to Steam", so nothing is added twice;
   - emulator games: skip a game whose file is already in the launch options of another shortcut (Steam ROM
     Manager's, for example); remove the tool's emulator shortcuts whose file is no longer in the ROM folders
     (never when a ROM folder can't be read);
   - games already in Steam are compared with what a first sync would write: name (Epic's current title),
     program, folder, launch options, overlay and controller switches, and the id that follows from them.
     Anything different is updated; the hidden flag, last-played time and any other field stay as they are.
8. **If Steam is running** and something must be written: run
   `steam.exe -shutdown` and wait up to 60 seconds. Steam is never killed. Steam rewrites `shortcuts.vdf` when it
   exits, so writing while it runs would be lost.
9. **Write `shortcuts.vdf`:** backup first, then write to a temporary file and swap it in, so the file is never
   half-written.
10. **Images:** for every synced shortcut, download the images it doesn't have yet into `config\grid`
    (Ubisoft Connect, EA app and GOG games: Steam's own library images of their Steam version, or the launcher's own
    images; for GOG those are the vertical cover, the wide cover and the background as banner; emulator games:
    SteamGridDB's images and icon, else Steam's images of a game with exactly the same title, see
    [Artwork and icons](user-guide.md#artwork-and-icons)):

    | File | Steam uses it for | Source (Epic image from Heroic's cache) |
    |---|---|---|
    | `<id>p.jpg/png` | Portrait cover in the library grid | tall box art |
    | `<id>.jpg/png` | Wide header | wide box art |
    | `<id>_hero.jpg/png` | Banner on the game's page | wide box art |
    | `<id>_logo.png` | Logo over the banner | Epic logo, or a transparent 1×1 image that hides the title text |

    Every image is checked on every sync. The tool records what it wrote in each slot (a SHA-256 hash and the
    source address, in `%LOCALAPPDATA%\SteamLibraryHub\artwork-<user>.json`):
    - missing image → downloaded;
    - image the tool wrote, source unchanged → left as is (no download);
    - image the tool wrote, Epic's image changed → downloaded again;
    - image that no longer matches what the tool wrote → you replaced it in Steam → kept;
    - image from before 0.4 (no record yet) → downloaded again once and recorded, as on a first sync.

    When a shortcut's id changes, its images and their records are renamed to the new id.
11. **Collections:** in `cloudstorage\cloud-storage-namespace-1.json`, create or update the "Epic Games", "GOG",
    "Ubisoft", "EA" and "Emulator" collections (a normal collection of yours named "GOG", "Ubisoft", "EA" or "Emulator" is added to instead), and update the exclusion list (`removed`) of your dynamic `Installed` collection (and any `--hide-uninstalled-in`
    ones): not-installed games in, installed games out. For your collections only the game lists,
    timestamp and version change. Only changed entries are rewritten; all
    other entries stay byte-for-byte. Unchanged collections aren't rewritten, so a sync with nothing new
    doesn't need to close Steam.
12. **Steam Store notes:** look up the Steam app of every synced game (see [Steam Store notes](user-guide.md#steam-store-notes)) and
    add or update the "Steam Store" note in its notes file: the store page link, or a store search when it isn't found.
13. **Start Steam** again if it was closed by the tool.

## What a shortcut contains

```text
AppName        Hades
Exe            "C:\Users\me\AppData\Local\SteamLibraryHub\SteamLibraryHub.exe"
StartDir       "C:\Users\me\AppData\Local\SteamLibraryHub"
LaunchOptions  play "heroic://launch?appName=Min&runner=legendary"
```

A GOG game's shortcut is the same, with Heroic's GOG link:

```text
AppName        The Witcher 3: Wild Hunt
LaunchOptions  play "heroic://launch?appName=1207664643&runner=gog"
```

- The game's install folder is **not** in the shortcut, so the same shortcut works before and after installing.
- The `heroic://` link is kept in the launch options, so Heroic recognises the shortcut as its own and its
  "Add to Steam" never creates a duplicate.
- Steam identifies a shortcut by `crc32(Exe + AppName) | 0x80000000`, the scheme used by Steam ROM Manager, BoilR
  and Heroic. The same number names the images and is listed in collections. Changing the exe path changes the
  id, which is why the tool renames images when that happens.

An emulator game's shortcut runs the same exe, with the system and the game file in the link:

```text
AppName        Super Mario World
Exe            "C:\Users\me\AppData\Local\SteamLibraryHub\SteamLibraryHub.exe"
StartDir       "C:\Users\me\AppData\Local\SteamLibraryHub"
LaunchOptions  play "emulator://snes/D:\ROMs\snes\Super Mario World (USA).sfc"
```

The emulator isn't in the shortcut: `play` picks it from `emulators.json` when the game starts, so updating or
moving an emulator doesn't break the shortcuts. The game file is what identifies the game: renaming or moving the
file makes it a new game.

## How an install is checked

Legendary exits with code 0 even for many failures, so the tool reports success only when **all** of these hold:

- exit code 0;
- Legendary printed `Finished installation process` (or `Download size is 0`);
- no `CRITICAL`, `Traceback`, `Installation failed after`, `third-party store` or
  `Failed to acquire installed data lock` in its output;
- no leftover resume file (`legendaryConfig\legendary\tmp\<id>.resume`);
- the game is in `installed.json`.

The command it runs, with `LEGENDARY_CONFIG_PATH` set to Heroic's folder and no keyboard input available:

```text
legendary.exe install <id> -y --platform Windows --base-path <folder> --skip-dlcs --skip-sdl
```

## Source layout

All paths are under [`src/SteamLibraryHub`](../src/SteamLibraryHub).

| File | Role |
|---|---|
| `Program.cs` | Command line: `sync`, `list`, `remove`, `restore`, `play`, options |
| `AppInfo.cs` | The version (from the csproj) and the User-Agent for web requests |
| `Menu.cs` | The start menu, the sync questions and `settings.json` |
| `Library/LibraryGame.cs` | One game from any launcher; recognises the tool's own shortcuts |
| `Library/EpicLibrary.cs` | Heroic library → games (apps, Ubisoft/EA-run Epic games) |
| `Library/GogLibrary.cs` | Heroic's GOG library → games (DLC and Galaxy runtimes left out, installed from `gog_store`) |
| `Library/UbisoftLibrary.cs`, `Library/EaLibrary.cs` | Ubisoft Connect and EA app games: owned and installed lists merged |
| `Library/UbisoftCache.cs`, `Library/EaOwned.cs` | The games you own there, read from each launcher's own files |
| `Steam/SteamOwnership.cs` | Which Steam games you have (local files or the Steam Web API) |
| `Sync.cs` | Plans and applies the sync; backups, atomic writes, Steam stop/start, image renames |
| `Restore.cs` | `restore` and `remove`: finds and removes everything the tool added, or one launcher's games, after one zip backup |
| `Launcher.cs` | `play`: launch through Heroic and wait; console install with progress, checks, prerequisites; GOG install through Heroic; start an emulator game in its emulator |
| `ShortcutTarget.cs` | What shortcuts point to (this exe, `dotnet` + dll, or Heroic directly) |
| `Heroic/HeroicInstall.cs` | Finds Heroic; reads the Epic and GOG library caches, both installed lists, default install path; Heroic's link format |
| `Steam/SteamInstall.cs` | Finds Steam and the user; clean shutdown and start |
| `Steam/ShortcutsFile.cs`, `Vdf/BinaryVdf.cs` | Binary `shortcuts.vdf` read/write that keeps everything it doesn't change |
| `Steam/ShortcutIds.cs` | CRC-32 and Steam's shortcut id scheme |
| `Steam/Collections.cs` | Edits Steam's collections file |
| `Artwork.cs` | Image download into `grid` |
| `SteamStore.cs` | Steam app lookup (GOG GamesDB for Epic and GOG games, Steam Store search) and the Steam notes files |
| `Emulation/EmulatorCatalog.cs` | The systems (folder names, file types) and the emulators (exe names, command lines, RetroArch cores), best first |
| `Emulation/RomScanner.cs` | Finds the games in the ROM folders: system from folder, file type or header; multi-disc games; game folders; names |
| `Emulation/EmulatorFinder.cs` | Finds the emulators on this PC; `emulators.json` |
| `Emulation/EmulatorLibrary.cs` | ROM scan plus emulators → games to sync; the `emulator://` link |
| `Emulation/SteamGridDb.cs` | SteamGridDB artwork and icon lookup, and its cache |
| `ConsoleLog.cs` | `last-sync.log`, and the "Press Enter to close" when started by double-click |

---

## What it changes on your PC, and how to undo it

| File | When | Backup |
|---|---|---|
| `Steam\userdata\<id>\config\shortcuts.vdf` | Sync, when games are added, updated or removed | Yes |
| `Steam\userdata\<id>\config\cloudstorage\cloud-storage-namespace-1.json` | Sync, when a collection changes | Yes |
| `Steam\userdata\<id>\config\grid\<id>*.png/jpg` | Sync: images written or refreshed; renamed when an id changes | No. Images you replaced in Steam are never overwritten |
| `%LOCALAPPDATA%\SteamLibraryHub\artwork-<id>.json` | Sync: which image the tool wrote in each slot | n/a |
| `Steam\userdata\<id>\2371090\remote\notes_shortcut_<name>` | Sync: the Steam Store note is added or updated | No. Only the tool's own note changes; your notes in the file stay |
| `%LOCALAPPDATA%\SteamLibraryHub\steam-appids.json` | Sync: which Steam app each game is | n/a |
| `%LOCALAPPDATA%\SteamLibraryHub\ea-library.json` | Sync or `list`: the EA games found so far, per EA account | n/a |
| `%LOCALAPPDATA%\SteamLibraryHub\last-sync.log` | Every sync: its output | n/a |
| `%LOCALAPPDATA%\SteamLibraryHub\settings.json` | Sync: your menu answers, Steam Web API key, ROM folders, emulator folders and SteamGridDB key | n/a |
| `%LOCALAPPDATA%\SteamLibraryHub\emulators.json` | Sync with emulator games, or `play` of one when its emulator is gone: the emulators found | n/a |
| `%LOCALAPPDATA%\SteamLibraryHub\steamgriddb.json` | Sync with emulator games and a SteamGridDB key: the images found for each game | n/a |
| `%APPDATA%\heroic\legendaryConfig\legendary\...` | Installing an Epic game from Steam (through Heroic's legendary.exe) | n/a, this is Heroic's normal data |
| Your chosen install folder | Installing a game from Steam | n/a |

Backups go to `%LOCALAPPDATA%\SteamLibraryHub\backups\<date-time>\`. Up to 0.10.0 the folder was
`%LOCALAPPDATA%\HeroicSteamSync`: its files are copied to the new one on the first run.

**Remove everything the tool added:** run `SteamLibraryHub.exe restore` (or choose 3 in the first menu). It undoes every
row of the table above except the last two, for every launcher, and keeps a zip of what it removed; see
[the user guide](user-guide.md#removing-everything-steam-as-it-was).
**Undo one sync:** close Steam, copy `shortcuts.vdf` (and `cloud-storage-namespace-1.json`) from the backup folder
back into `Steam\userdata\<id>\config\` (and its `cloudstorage` subfolder), start Steam.
Heroic's GOG files (`store_cache\gog_library.json`, `gog_store\installed.json`) are only read; GOG installs from
Steam are done by Heroic itself.
**Uninstall a game:** use Heroic (Epic and GOG). Then run the sync so it leaves *Installed*.

### What the restore counts as the tool's

The restore finds what to remove by recognising it, so it also works after syncs made by older versions. A new
launcher or feature is covered as long as it follows these rules:

| What | Recognised by |
|---|---|
| Shortcuts | They start this program (`SteamLibraryHub*.exe`, or `HeroicSteamSync*.exe` up to 0.10.0, the running exe, or `dotnet` with `SteamLibraryHub.dll`). A shortcut in Heroic's own format (`heroic://` without this program) counts only when the tool kept images for it (`artwork-<id>.json`) |
| Collections | Their key starts with `user-collections.heroicsync-` (made with `Collections.SetOwnCollection`, `SetOwnDynamicCollection` or `FillCollection`); also the library shelves that show them |
| Games in your collections | Ids of the removed shortcuts, of the slots in `artwork-<id>.json` and of the games in the tool's own collections, unless a shortcut that stays has the same id |
| Images | `grid\<id>p`, `<id>`, `<id>_hero`, `<id>_logo`, `<id>_icon` (any image type), `<id>.json` and `.tmp` leftovers, for the ids above |
| Notes | The note with id `heroicsync-steam-store` |
| Files | Everything in `%LOCALAPPDATA%\SteamLibraryHub` except `.exe`, `.dll`, `.pdb` and `SteamLibraryHub.*` files, and `*.heroicsync.tmp` next to Steam's files |

So: start new shortcuts through this program, make collections with those helpers, and keep any file the tool
writes in `SyncOptions.StateDir`. Anything else needs its own step in `Restore.cs`.
