# User guide

[← Back to the README](../README.md)

## Contents

- [Running it](#running-it)
- [The sync menu](#the-sync-menu)
- [GOG](#gog)
- [Ubisoft Connect and EA app](#ubisoft-connect-and-ea-app)
- [Emulator games](#emulator-games)
- [Playing and installing from Steam](#playing-and-installing-from-steam)
- [Installed or not: how it appears in Steam](#installed-or-not-how-it-appears-in-steam)
- [Steam Store notes](#steam-store-notes)
- [Game icons](#game-icons)
- [Removing everything: Steam as it was](#removing-everything-steam-as-it-was)

---

## Running it

Run the sync again when:

- you bought or claimed Epic or GOG games: **open Heroic first** so its library refreshes, close it, then sync;
- you got Ubisoft Connect or EA app games: **open that launcher first**, wait until your library shows, then sync;
- you installed or uninstalled games: the sync puts them in or takes them out of **Installed**;
- you moved the exe.

Before syncing, the tool checks the launchers you picked: Heroic (signed in to Epic for Epic games, and to GOG for
GOG games), Ubisoft Connect and the EA app.
For each one that isn't installed it offers to install it with winget, Windows' own installer (or opens the
download page when winget isn't there). For one that's installed but never signed in, it offers to open it and
shows what to do there. Say no and that launcher is skipped for this sync only. When the sync isn't started by
hand (`--no-menu`, a scheduled task), it only reports what's missing.

A typical run (after the menu):

```text
Checking your launchers
-----------------------
  [OK] Heroic Games Launcher: ready
  [OK] Heroic Games Launcher (GOG): ready
  [OK] Ubisoft Connect: ready
  [!!] EA app: not installed. It's needed for your EA games.
    Install EA app now? [Y/n]:

Reading your game libraries
---------------------------
       Syncing: Ubisoft Connect, EA app, Epic Games, GOG - every copy from every launcher
  [OK] Epic library (Heroic): 163 games (12 installed), 1 apps, 1 run by Ubisoft Connect / the EA app, 41 DLC ignored.
  [OK] GOG library (Heroic): 58 games (3 installed), 9 DLC ignored.
  [OK] Ubisoft Connect: 20 games (1 installed).
  [OK] EA app: 34 games (0 installed).

Finding each game on the Steam Store
------------------------------------
       Looking up 275 games (only new ones take time; answers are remembered)...
  [OK] 214 of 275 games are also sold on Steam.

What changes in Steam
---------------------
  New games (3):
    + SKULL AND BONES™  [Ubisoft Connect]  (not installed yet)
    + Hades  (not installed yet)
    + Hades (GOG)  [GOG]  (not installed yet)
  Removed (1):
    x Discord (an app, not a game)
  Not added (1):
    - Assassin's Creed Valhalla: already in Steam as "Assassins Creed: Valhalla", a shortcut to its game folder
  [OK] 3 new, 0 updated, 1 removed, 219 already up to date.

Updating Steam
--------------
  [OK] Images: 4 downloaded, 648 already up to date.
  [OK] Icons: 2 set, 160 already set or without a Steam icon.
       Closing Steam while its files are updated. It starts again by itself at the end...
  [OK] Games saved to Steam.
  [OK] Collections updated.
  [OK] Steam Store links (in each game's Notes): 1 written, 162 already up to date; 23 games not found on Steam link to a Store search instead.
       Starting Steam again...

  [OK] All done. Your games are in Steam.
```

**Every run is a full sync, like the first one.** For the games already in Steam it re-applies everything the
first sync would write: what the shortcut runs, the game's current Epic title, the overlay and controller
switches, the images, the collections and the Steam Store notes. Only what is out of date is actually written, so running it twice in a
row changes nothing the second time, and in that case it doesn't need to close Steam.
Your own choices stay: a game you hid in Steam stays hidden, and an image you replaced in Steam is kept.

**Exit codes:** `0` done · `1` error (message shown) · `2` Steam is running and `--no-restart-steam` was given ·
`3` Steam didn't close within 60 seconds (nothing was changed).

---

## The sync menu

When you start the program by hand (double-click or a terminal), it first asks what you want to do. Enter alone syncs:

```text
What do you want to do?
-----------------------
  1. Sync my games to Steam
  2. Remove one launcher's games from Steam (for example only EA, or only Epic Games)
  3. Undo everything: remove all this tool added, and restore Steam as it was
  4. Exit

  Choices 2 and 3 first show what would be removed, and ask before changing anything.
  Type a number and press Enter. Just Enter syncs [1]:
```

**2** [removes one launcher's games](#removing-one-launchers-games) and **3**
[removes everything](#removing-everything-steam-as-it-was). The sync asks two questions, then whether to add your
[emulator games](#emulator-games):

```text
Which games do you want in Steam?
---------------------------------
  1. Ubisoft Connect games
  2. EA app games
  3. Epic Games games (through Heroic)
  4. GOG games (through Heroic)
  5. All of them

  Type one or more numbers (for example 1 3) and press Enter.
  Just Enter keeps your last choice [5]:

Games you own more than once
----------------------------
  1. Skip games I already have on Steam, and add each game only once
  2. Add every copy, from every launcher

  Type 1 or 2 and press Enter. Just Enter keeps your last choice [2]:
```

- **Several launchers:** type several numbers (`1 3`, `1,3` or `13`). `5` is all four.
- **Enter alone** keeps the answer in brackets: your last answer, remembered in
  `%LOCALAPPDATA%\SteamLibraryHub\settings.json`. The first time it is `5` and `2`. "All of them" stays all of them
  when a launcher is added: if you picked all three launchers before 0.9, GOG is now included too. If you don't use
  GOG, type `1 2 3` once.
- **A launcher you don't pick is left as it is:** its games are not added, and the shortcuts an earlier sync made
  for it are not updated or removed.
- **Epic games run by Ubisoft Connect or the EA app** (bought on Epic, such as SKULL AND BONES™) belong to choice 1
  or 2, because those launchers run them; see [below](#ubisoft-connect-and-ea-app).
- **After removing every launcher's games** the answer in brackets is `none`: Enter adds no launcher back.

### 1. Only games you don't have on Steam

- **Games you have on Steam are left out.** A game counts as "on Steam" when its Steam version (found as for the
  [Steam Store notes](#steam-store-notes)) is one of your Steam games. A shortcut that an earlier sync added for such
  a game is **removed** (with a backup, and listed as `x remove ... (you have it on Steam)`).
- **One copy of each game** across Epic, GOG, Ubisoft Connect, the EA app and the non-Steam games already in your
  library. Copies are the same game when they have the same Steam version or the same title (letters and digits
  only, so `Assassin's Creed® Valhalla` and `Assassins Creed: Valhalla` match). Which copy stays:
  1. a shortcut already in Steam that this tool didn't make (yours, BoilR's...);
  2. an installed copy;
  3. a copy the tool already synced;
  4. Epic, then Ubisoft Connect, then the EA app, then GOG.

  The others are skipped (`you also have it from Ubisoft Connect`), or removed if an earlier sync had added them.

**Which Steam games you have.** Without help the tool only knows the Steam games **installed or played on this
PC** (`steamapps\libraryfolders.vdf` and your `localconfig.vdf`). A game you own on Steam but never installed or
started here is not known, and its Epic copy is still added. For your whole Steam library, give the tool a
**Steam Web API key**:

1. Open <https://steamcommunity.com/dev/apikey> signed in to Steam, enter any domain name (e.g. `localhost`),
   accept the terms and copy the key.
2. Paste it when the menu asks for it (the first time you pick 1), or run once with
   `--steam-api-key <key>`. It is saved in `settings.json` (plain text, readable by your Windows account).
   Remove it with `--steam-api-key ""`.

With the key, the list comes from Steam's `IPlayerService/GetOwnedGames`, including free games you played.

### 2. Multiple copies

Every copy from every picked launcher gets its own shortcut, as in 0.5. When two launchers have the same game, the
second copy's name gets its store in brackets, e.g. `Far Cry 3 (Ubisoft Connect)`: Steam identifies a non-Steam
game by its program and name, so two shortcuts with the same name would collide. GOG copies come last in this
order (`Hades (GOG)`), so adding GOG never renames a game an earlier sync added. A shortcut you or another tool
made for the same installed game (pointing into its game folder, BoilR's `uplay://` shortcut, or a GOG Galaxy
shortcut) still counts as that copy, so it is not added twice.

### Without the menu

The menu is skipped when the input isn't a keyboard (scheduled tasks, scripts) or with `--no-menu`; the last
answers are used. The options `--sources`, `--one-copy` / `--all-copies`, `--steam-api-key`, `--roms` /
`--no-emulators` and `--steamgriddb-key` answer the questions from the command line, and are remembered too:

```powershell
.\SteamLibraryHub.exe --sources epic,gog,ubisoft --one-copy
.\SteamLibraryHub.exe --sources all --all-copies --no-pause
.\SteamLibraryHub.exe --roms "D:\ROMs" --steamgriddb-key <your key>
```

---

## GOG

Your GOG games come from **Heroic**, signed in to GOG (Heroic's **Log in → GOG**), so you don't need GOG Galaxy.
They are handled the way Epic games are:

| | GOG |
|---|---|
| Games found | Every game of your GOG library, from Heroic's cache `%APPDATA%\heroic\store_cache\gog_library.json` (which Heroic fills from GOG). DLC and Heroic's "Galaxy Common Redistributables" are left out |
| Installed | The games in Heroic's `%APPDATA%\heroic\gog_store\installed.json`: installed from Heroic, or from Play in Steam |
| The shortcut runs | `SteamLibraryHub.exe play "heroic://launch?appName=<GOG id>&runner=gog"`, the same program as Epic games. The `heroic://` link is the one Heroic's own "Add to Steam" writes, so Heroic never adds a second shortcut |
| Play | Installed: through Heroic, and the tool stays running while the game runs, so Steam shows you as playing. Not installed: Heroic installs it ([below](#not-installed-gog-game)) |
| Images | Steam's library images when the game is sold on Steam; otherwise GOG's vertical cover, wide cover and background, with the title text hidden on the banner |
| Icon | Steam's icon of the game when it's sold on Steam; otherwise GOG's square icon |
| Collection | **GOG**. If you already have a normal collection named GOG, the games are added to it and nothing in it is removed |
| Steam Store note | Found through GOG GamesDB (`gamesdb.gog.com/platforms/gog/external_releases/<GOG id>`), then the Steam Store search |

- **Buy or claim a GOG game:** open Heroic so its GOG library refreshes, close it, then sync.
- **Games installed with GOG Galaxy** aren't in Heroic's list, so they count as not installed and Play offers to
  install them again. In Heroic, open the game and choose **Import game** with its folder; Heroic then knows it, and
  the next sync counts it as installed.
- **Already in Steam another way:** a shortcut to GOG Galaxy for the game (`GalaxyClient.exe /command=runGame
  /gameId=<id>`, as BoilR and Playnite make it) or a shortcut into its game folder is kept, the game isn't added a
  second time, and that shortcut goes in the **GOG** collection.
- `--direct-heroic` points GOG shortcuts straight at Heroic too (`Heroic.exe --no-gui heroic://...`).

---

## Ubisoft Connect and EA app

| | Ubisoft Connect | EA app |
|---|---|---|
| Games found | All the games you own (see below), plus installed ones: `HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\<id>` with an existing `InstallDir`, named by the `Uplay Install <id>` uninstall entry (as BoilR does) | All the games you own (see below), plus installed ones: every game folder with `__Installer\installerdata.xml` (title and content ids), found from the uninstall entries, the EA app's download folder setting and the usual `EA Games` folders |
| The shortcut runs | `SteamLibraryHub.exe play "uplay://launch/<id>/0"` | `SteamLibraryHub.exe play "origin2://game/launch?offerIds=<content ids>&autoDownload=1"` (the EA app reads these ids as the game's content ids) |
| Play | Opens the link: Ubisoft Connect starts the game. The tool stays running while a program from the game's folder runs, so Steam shows you as playing | The same, with the EA app |
| Images | Steam's library images of the game's Steam version, when it is sold on Steam and has them; otherwise the launcher's own cover | The same |

**Where the list of owned games comes from.** The tool never asks for your Ubisoft or EA sign-in, and doesn't read
your sign-in files:

- **Ubisoft Connect** keeps your library in encrypted files on this PC (`%LOCALAPPDATA%\Ubisoft Game Launcher\cache`).
  Windows opens their key for your own Windows account, so the tool reads them locally. DLC is left out, and so are
  games bought on Steam that only run through Ubisoft Connect.
- **EA app:** it writes the ids of the games in your library to its log
  (`%LOCALAPPDATA%\Electronic Arts\EA Desktop\Logs`). The tool looks those ids up in EA's public catalog for titles
  and covers; only the ids are sent. The log starts over with the EA app, so the result is remembered per account in
  `%LOCALAPPDATA%\SteamLibraryHub\ea-library.json`. A refunded game therefore stays until you delete that file.

If a list can't be read, the tool says so, adds only the installed games of that launcher, and `--prune` removes
nothing there.

**Not installed yet?** Play opens the game's install page in Ubisoft Connect, or asks the EA app to download it.
Once it's installed, Play starts it. Sync again to have it counted in **Installed**.

**Epic games run by Ubisoft Connect or the EA app** (Epic's catalog names a "third-party managed" launcher; in your
library: SKULL AND BONES™) keep Heroic's link like every Epic game, so they stay in the **Epic Games** collection.
Play runs Heroic's `legendary.exe launch <id> --ubisoft` (or `--origin`), which opens Ubisoft Connect (or the EA
app) signed in with your Epic account; that launcher installs the game if needed and starts it. When Ubisoft
Connect has installed the same game, it isn't added a second time from the Ubisoft Connect list.

**Apps:** Epic sells some apps (Discord, ...). Epic's catalog files them under *software* without the *games*
category (Legendary's `metadata\<id>.json`), so the sync leaves them out and removes a shortcut an earlier sync made
for them. `--include-apps` adds them anyway.

---

## Emulator games

The tool can also put the games of the emulators on your PC into Steam: it looks through a folder of ROMs you
choose, adds every game it recognises as a Steam game, with artwork and an icon when they can be found, and puts
them all in an **Emulator** collection. **Play** in Steam starts the game in its emulator. The tool doesn't
download games, BIOS files or emulators: use copies of games you own.

It's off until you turn it on. The menu asks after the launcher questions:

```text
Emulator games
--------------
  Games for the emulators on this PC (RetroArch, Dolphin, PCSX2, DuckStation, PPSSPP...), found in your
  folder of ROMs, in their own "Emulator" collection.
  1. Add them (a folder window opens so you can choose the folder with your ROMs)
  2. Don't add emulator games
```

Once a folder is chosen, the question offers **1** (that folder again), **2** (another folder) and **3** (none).
From the command line: `--roms <folder>` turns them on (repeat it for several folders), `--no-emulators` turns
them off. Both are remembered, like the other answers.

### How to lay out the ROM folder

The way every emulator front-end does (EmuDeck, ES-DE, RetroBat, LaunchBox, Steam ROM Manager): **a folder per
system**, named after it. Subfolders inside it are fine.

```text
D:\ROMs
├─ snes\Super Mario World (USA).sfc
├─ psx\Final Fantasy VII (USA).m3u           ← plus its three .chd discs
├─ ps2\God of War (USA).iso
├─ gc\Super Mario Sunshine (USA).rvz
└─ Nintendo - Game Boy Advance\Pokemon - Emerald Version (USA, Europe).gba
```

- **Folder names:** short names (`nes`, `snes`, `n64`, `gb`, `gbc`, `gba`, `nds`, `3ds`, `gc`, `wii`, `wiiu`,
  `switch`, `psx`, `ps2`, `psp`, `ps3`, `genesis`/`megadrive`, `mastersystem`, `gamegear`, `segacd`, `32x`, `saturn`,
  `dreamcast`, `pcengine`, `atari2600`, `xbox`, `xbox360`...), full names (`Super Nintendo`, `PlayStation 2`) and
  No-Intro names (`Nintendo - Game Boy Advance`) all work. Case, spaces and punctuation don't matter.
- **Outside such folders,** file types that only one system uses are enough (`.sfc`, `.gba`, `.nds`, `.nsp`,
  `.wbfs`...). For `.iso`, `.rvz`, `.wia`, `.gcz`, `.bin`, `.cue` and `.pbp` the tool reads the file's header, which
  tells GameCube, Wii, PSP, PS2, Xbox, PS1, Saturn, Sega CD and Genesis games apart. Files it still can't place (a
  `.chd` or `.zip` in a mixed folder, for example) are counted in the output, with the advice to move them into a
  system folder.
- **Multi-disc games count once:** a `.m3u` playlist wins over its discs, a `.cue` or `.gdi` over its track files,
  and without a playlist disc 1 starts the game.
- **Game folders:** a PS3 game folder (`PS3_GAME\USRDIR\EBOOT.BIN`, name from its `PARAM.SFO`), a Wii U game
  folder (`code\*.rpx`, name from `meta\meta.xml`) and an Xbox 360 folder (`default.xex`) are one game each.
- **Left out:** `bios`, `media`, `images`, `videos`, `manuals`, `saves`, `states`, `cheats`, `updates` and `dlc`
  folders, hidden folders and folders starting with `.`, and Switch updates and DLC (recognised by their title id).
- **Names in Steam:** the file's name without region, language and version tags, with a trailing ", The" moved to
  the front and the first " - " turned into ": ". `Legend of Zelda, The - A Link to the Past (USA) (Rev 1).sfc`
  becomes **The Legend of Zelda: A Link to the Past**. Two files that would get the same name in one system (two
  regions of a game) keep their file names; a `.cue` and a `.chd` of the same disc count once. The same game on two
  systems gets the system in brackets for the second one, e.g. **Tetris (NES)**.

### Which emulator plays each system

The tool looks for these emulators on your PC and picks, for each system, the first one it finds in this order:

| System | Emulators, best first |
|---|---|
| NES | RetroArch (Mesen, Nestopia, FCEUmm or QuickNES core), Mesen |
| SNES | RetroArch (Snes9x, bsnes or Mesen-S core), Snes9x, Mesen |
| Nintendo 64 | RetroArch (Mupen64Plus-Next or ParaLLEl N64 core), Rosalie's Mupen GUI, Project64 |
| Game Boy, Game Boy Color | RetroArch (Gambatte, SameBoy, mGBA or Gearboy core), mGBA |
| Game Boy Advance | RetroArch (mGBA, VBA Next, VBA-M or gpSP core), mGBA |
| Nintendo DS | melonDS, RetroArch (melonDS DS, melonDS or DeSmuME core) |
| Nintendo 3DS | Azahar, Lime3DS, Citra, RetroArch (Citra core) |
| GameCube, Wii | Dolphin, RetroArch (Dolphin core) |
| Wii U | Cemu |
| Switch | Ryujinx, Eden, Citron, Sudachi, suyu, yuzu |
| PlayStation | DuckStation, RetroArch (SwanStation, Beetle PSX HW, PCSX ReARMed or Beetle PSX core) |
| PlayStation 2 | PCSX2, RetroArch (LRPS2 or Play! core) |
| PSP | PPSSPP, RetroArch (PPSSPP core) |
| PlayStation 3 | RPCS3 |
| Genesis / Mega Drive, Master System, Game Gear, Sega CD, 32X | RetroArch (Genesis Plus GX, PicoDrive or Gearsystem core) |
| Saturn | RetroArch (Beetle Saturn, Kronos, YabaSanshiro or Yabause core) |
| Dreamcast | Flycast, RetroArch (Flycast core), Redream |
| PC Engine and PC Engine CD, Atari 2600 and 7800, Lynx, Jaguar, Neo Geo Pocket, WonderSwan, Virtual Boy, ColecoVision, MSX, 3DO | RetroArch with the matching core (Beetle PCE, Stella, ProSystem, Handy, Virtual Jaguar, Beetle NeoPop, Beetle Cygne, Beetle VB, Gearcoleco, blueMSX, Opera) |
| Xbox | xemu |
| Xbox 360 | Xenia |

- **RetroArch counts for a system only with one of its cores installed** (RetroArch's `cores` folder). When none
  is there, the output says which core to download (RetroArch: *Main Menu → Load Core → Download a Core*).
- **Where it looks:** the folders you gave with `--emulators-folder`, the folders next to your ROM folder whose name
  says "emu..." (RetroBat's and LaunchBox's `Emulators` folders), then Program Files, AppData (EmuDeck keeps its
  emulators in `%APPDATA%\EmuDeck\Emulators`), your user folder, Downloads, Desktop and Documents, the top folders of
  every drive (`C:\RetroArch-Win64`, `D:\Emulators`...) and their `Games` folders, Scoop and winget packages,
  Steam's RetroArch, and the install folders in Windows' installed-programs list. Only folders whose name sounds
  like an emulator are opened, a few levels deep.
- **A system without an emulator:** its games aren't added, and the output says what to install. When the sync is
  started by hand, it also offers to pick the folder where your emulator is; that folder is remembered.
- **What Play runs:** the shortcut runs `SteamLibraryHub.exe play "emulator://<system>/<game file>"`. The tool starts
  the emulator from its own folder with the game, full screen where the emulator has an option for it (the command
  lines Steam ROM Manager uses: `retroarch.exe -L cores\<core>_libretro.dll <game>`, `Dolphin.exe -b -e <game>`,
  `pcsx2-qt.exe <game> -batch -fullscreen -nogui`, `duckstation-qt... -batch -fullscreen <game>`, ...), and stays
  running until the emulator closes, so Steam shows you as playing and the overlay and Steam Input work. The emulator
  is chosen when you press Play, from the ones the last sync found (`%LOCALAPPDATA%\SteamLibraryHub\emulators.json`),
  so a shortcut keeps working when you update or move an emulator; if it's gone, the PC is searched again.

### Artwork and icons

Emulator games aren't sold on Steam, so their images come from **SteamGridDB** (<https://www.steamgriddb.com>), the
community site Steam ROM Manager, BoilR and Heroic use: a portrait cover, a wide header, a banner (hero), a logo and
an icon for the library list, static images only, without NSFW or humor ones. It needs a **free API key**:

1. Sign in at <https://www.steamgriddb.com> (with your Steam account).
2. Open <https://www.steamgriddb.com/profile/preferences/api> and copy your API key.
3. Paste it when the menu asks (the first time emulator games are on), or run once with
   `--steamgriddb-key <key>`. It is saved in `settings.json`; `--steamgriddb-key ""` removes it.

Each game is looked up by its name; an exact title match wins, otherwise SteamGridDB's first answer. The answers are
remembered in `%LOCALAPPDATA%\SteamLibraryHub\steamgriddb.json` (games it doesn't know are asked again after 30
days, the others after 90 days or with `--redownload-images`). Games SteamGridDB doesn't have, and every game when
there's no key, get Steam's own images and icon when a game with exactly the same title is sold on Steam. Images
you change in Steam are kept, as for every other game. Emulator games get no Steam Store note.

### What the sync does with them

- **Collection:** all emulator games go in **Emulator** (added to a normal collection of yours with that name, if
  you have one). They also count as installed in your **Installed** collection.
- **A game whose file is gone** (deleted, renamed, moved out of your ROM folders) has its shortcut removed at the
  next sync, with the usual backup. When a ROM folder isn't there at all (a drive that isn't connected), no emulator
  game is removed. A game whose system has no emulator any more keeps its shortcut too.
- **A game already in Steam** through a shortcut of yours or of Steam ROM Manager (its launch options name the same
  file) isn't added twice; it's only put in the **Emulator** collection.
- **"Only games I don't have on Steam"** doesn't apply to emulator games: they are always added.
- **Turning emulator games off** leaves the shortcuts already in Steam as they are, like a launcher you don't pick.

---

## Playing and installing from Steam

**Close Heroic before pressing Play in Steam** (Epic and GOG games). Heroic allows only one copy of itself. If it's already open, the
game is started by that window instead of by Steam's shortcut, and the Steam overlay and Steam Input (controller)
don't attach (Heroic issue #3619). The tool warns you when this happens and still keeps Steam's "Playing" status.

### Installed game

1. Steam runs `SteamLibraryHub.exe play "heroic://launch?appName=<id>&runner=legendary"`.
2. The tool finds the game in Legendary's installed list, starts `Heroic.exe --no-gui` with that link, and hides
   its own console window.
3. Heroic signs in to Epic for the game, runs its update check and cloud-save sync (according to Heroic's
   settings), and starts the game.
4. The tool stays running in the background until the game ends, so Steam shows you as playing. It watches the
   Heroic process and every process running from the game's install folder, checking every 2 seconds. It stops
   after the game's processes have been gone for about 6 seconds, or after 90 seconds if the game never started.

### Not-installed game

A console window opens:

```text
Hades is not installed yet.

Download: 9.87 GB   Size on disk: 15.21 GB
Where do you want to install it? The game gets its own folder inside the one you choose.
A folder window is open (if you don't see it, look behind this window or in the taskbar).
Install folder: D:\Games\Heroic

Downloading Hades into D:\Games\Heroic. Press Ctrl+C to stop; pressing Play again resumes.

[#################-------------]   55.5%  5.48 GB    42.5 MB/s  ETA 00:01:40
Finished installation process in 245.10 seconds.

Hades is installed.

This game needs Microsoft Visual C++ 2015-2022. Install it now? Windows may ask for permission. [Y/n]:

Show Hades in your "Installed" collection now? Steam closes and starts again (about 20 seconds). [Y/n]:
Closing Steam...
Hades is now in your "Installed" collection.
Starting Steam again...

Press Play on Hades in Steam to start it.
```

- **Folder:** a Windows folder window opens with Heroic's default install path selected. Press OK to use it, or
  pick (or create) another folder. If you close the window, the console asks instead: Enter for Heroic's folder,
  **B** to open the window again, a full path, or **Q** to cancel. The game goes into its own subfolder. The tool
  checks there is enough free space first.
- **Download:** done by the `legendary.exe` that ships with Heroic, with Heroic's own settings folder, so Heroic
  sees the game as installed too. It uses the same options Heroic uses: Windows build, no DLC, no
  optional-component prompt.
- **Stop and resume:** Ctrl+C stops the download. Press Play again later and it continues where it stopped.
- **Stalled downloads:** if progress doesn't move for 10 minutes (for example, the network dropped), the
  download is stopped and you can resume it with Play.
- **Prerequisites:** if the game lists any (Visual C++, DirectX, ...), the tool offers to run their installer.
  Legendary skips them when run unattended, and Heroic doesn't run them on Windows.
- **DLC:** not downloaded. Install DLC from Heroic if you need it.
- **"Installed" collection:** if you have a dynamic **Installed** collection, the game is put in it right away.
  Steam keeps collections in memory while it's open, so the tool asks first, closes Steam, updates the collection
  and starts Steam again; then press Play in Steam. Say no and it happens at your next sync. Games installed or
  uninstalled in Heroic, the EA app or Ubisoft Connect move in or out at the next sync.
- While the download runs, Steam shows you as "Playing" the game, because Steam started the tool.

### Not-installed GOG game

GOG downloads are done by Heroic itself (with gogdl, its GOG downloader), so Play opens Heroic on the game:

```text
The Witcher 3: Wild Hunt is not installed yet. Heroic installs GOG games: it opens now and asks whether to install it.
  1. Choose Yes. (If you don't see Heroic, open it from its icon in the system tray, next to the clock.)
  2. In Heroic's install window, choose the folder and press Install.
  3. Heroic shows the download. Leave this window open: it notices when the game is installed.

You can also close this window: your next sync then puts The Witcher 3: Wild Hunt in your "Installed" collection.

Waiting for Heroic to install it...
The Witcher 3: Wild Hunt is installed.

Show The Witcher 3: Wild Hunt in your "Installed" collection now? Steam closes and starts again (about 20 seconds). [Y/n]:
Closing Steam...
The Witcher 3: Wild Hunt is now in your "Installed" collection.
Starting Steam again...

Close Heroic (also from the system tray), then press Play on The Witcher 3: Wild Hunt in Steam to start it.
```

- **Heroic's question:** Heroic asks "... Is Not Installed, do you wish to Install it?" and opens its own install
  window, with its folder, language and DLC choices. Heroic also installs what the game needs (Visual C++, ...).
- **Waiting:** the console checks Heroic's installed list every 3 seconds. If you close Heroic before the game is
  installed, it stops waiting. Downloading in Heroic without this window open is fine too: sync afterwards.
- **"Installed" collection:** as for Epic games, the game is put in it right away (Steam restarts, the tool asks
  first). Then close Heroic and press Play in Steam, so the overlay and controller support attach.

---

## Installed or not: how it appears in Steam

Steam treats **every non-Steam shortcut as installed**. `shortcuts.vdf` has no field to say otherwise, so
Steam's built-in filters, such as **Ready to play** and installed-only views, always include all your Epic games.
No tool can change that from outside Steam.

What the tool does instead:

| Where | What you see |
|---|---|
| **Epic Games** collection | All your Epic games |
| **GOG** collection | All your GOG games (added to your own normal collection named GOG if you have one) |
| **Emulator** collection | Your [emulator games](#emulator-games), always counted as installed |
| **Ubisoft** and **EA** collections | Your Ubisoft Connect and EA app games. If you already have a normal collection with that name, they are added to it and nothing in it is removed; otherwise the tool creates it. A Ubisoft or EA game bought on Epic stays in **Epic Games** |
| Your dynamic **Installed** collection (by default) | Only the synced games that are really installed. The others are excluded with Steam's own "remove from this collection" list; they come back automatically once installed. Other games you excluded yourself stay excluded |
| **Steam** collection | Only the games of your Steam account: a dynamic collection (filter: type Games) with every non-Steam shortcut (synced or made by you or another tool) taken out with Steam's "remove from this collection" list. Steam games you buy later appear by themselves; shortcuts added later are taken out on the next sync. Turn it off with `--no-steam-collection` |
| Other collections of yours, with `--hide-uninstalled-in <name>` | The same, for that collection |
| Steam's built-in installed filter (left panel, *Ready to play*) | Still all Epic games: Steam has no installed flag for non-Steam games |

Installed status comes from Legendary's `installed.json` in Heroic's folder (Epic) and Heroic's
`gog_store\installed.json` (GOG), so a game installed from Steam or from Heroic counts as soon as it's installed. The collections are rewritten when you run the sync, and right after
an Epic or GOG game is installed from Steam (see above): Steam can't be edited while it's running.

Collections are written to Steam's local collections file, which Steam then syncs to your account, with a
`version` field the way Steam ROM Manager writes them. Versions 0.2–0.4 also created "Epic Games - Installed" and
"Epic Games - Not installed"; 0.5 removes them if they exist.

---

## Steam Store notes

Steam has no "store page" field for non-Steam games, so the link goes into the game's **Notes** panel (right side
of the game's page). Every synced game gets one note. For a game that is also sold on Steam, it links to its store
page:

```text
Steam Store
Steam Store: https://store.steampowered.com/app/384190/
```

For a game whose Steam version wasn't found (an Epic or GOG exclusive, or a title spelled differently on Steam), it links
to the Steam Store search for the game's title instead, and the next sync that finds the game replaces it with the
store page link:

```text
Steam Store
Steam Store search: https://store.steampowered.com/search/?term=Epic%20Exclusive
```

- **Finding the Steam version:** first GOG's public GamesDB, which links each Epic and GOG game to its other store
  releases (the lookup Heroic uses: `gamesdb.gog.com/platforms/epic/external_releases/<Epic id>`, and
  `platforms/gog/...` with the GOG id). If it doesn't
  know the game, the Steam Store search by title, accepted only on an exact match (case, punctuation and ™/®
  ignored). Ubisoft Connect and EA app games use the title search only.
- **Remembered:** results are saved in `%LOCALAPPDATA%\SteamLibraryHub\steam-appids.json`, so later syncs don't look
  them up again. "Not on Steam" is checked again after 30 days; a lookup that failed because you were offline is
  tried again on the next sync.
- **Where:** Steam keeps notes as one file per game in `Steam\userdata\<id>\2371090\remote\`
  (2371090 is Steam's notes app). For a non-Steam game the file is `notes_shortcut_<name>`, with spaces and ASCII
  punctuation in the name replaced by `_` (letters such as ™ or é are kept), and the shortcut's name is also stored
  inside the file as `shortcut_name`. The format isn't documented by Valve; this follows Steam's own notes code
  (`GameNotesCloudStore` in Steam's web scripts). Versions up to 0.7.1 dropped ™ and accented letters from the file
  name, so Steam never found those notes; 0.8 deletes such files when they hold only the tool's note.
- **Steam is closed while notes are written**, like for the other files: an open Steam keeps its own copy of the
  notes and can write it back over the new ones.
- **Your notes are safe:** the tool only adds or updates its own note (id `heroicsync-steam-store`). Notes you wrote
  in the same file are kept as they are, and a notes file it doesn't understand is left untouched.
- Turn it off with `--no-store-notes`.

---

## Game icons

Games found on Steam get the small icon Steam shows for them in the library list, so they look like Steam games
there. The icon's address comes from Steam's public `ICommunityService/GetApps` (no key needed); the image is saved
as `Steam\userdata\<id>\config\grid\<shortcut id>_icon.jpg` and set as the shortcut's icon. An icon you chose
yourself in the shortcut's properties is kept. GOG games not sold on Steam (or without a Steam icon) get GOG's own
square icon; emulator games get their icon from SteamGridDB when you have a key ([details](#artwork-and-icons)).
Other games not sold on Steam keep Steam's default icon. Turn it off with
`--no-icons` (or `--no-art`, which skips every image).

---

## Removing one launcher's games

Choice **2** of the first menu takes the games of one launcher (or several) out of Steam and leaves everything else as
it is. It lists only the launchers that have games in Steam, and Enter goes back. From a terminal:

```powershell
.\SteamLibraryHub.exe remove ea --dry-run     # shows what would be removed; changes nothing
.\SteamLibraryHub.exe remove ea               # shows it, asks, then does it
.\SteamLibraryHub.exe remove epic,emulators   # several: epic, gog, ubisoft, ea, emulators
```

- **What goes:** the launcher's games that this tool added, their images, icons and "Steam Store" notes, and the
  tool's collection for them ("EA", for example). They are also taken out of your own collections, which stay.
- **What stays:** the other launchers' games, the shortcuts you or other tools made, your notes, the launcher itself and
  every installed game.
- **Later syncs leave the launcher out**, also scheduled ones with `--no-menu`: it's no longer one of your saved
  launchers. To get the games back, run the sync and pick the launcher again (or `--sources`).
- **Games bought on Epic that Ubisoft Connect or the EA app runs** go with the launcher that runs them, as in the sync
  menu. Removing Epic keeps them, and the preview says how many.
- **A backup** of every file it changes goes to `%LOCALAPPDATA%\SteamLibraryHub\backups`, as a zip with a "How to
  undo.txt" inside (`--no-backup` skips it). Every Steam account on this PC is changed (pick one with `--user`), and
  Steam is closed and started again as for the sync.

---

## Removing everything: Steam as it was

The restore takes out of Steam, and off this PC, everything the tool ever added, for every launcher you synced. Start
it with choice **3** of the first menu (**R** works too), or from a terminal:

```powershell
.\SteamLibraryHub.exe restore --dry-run   # shows what would be removed; changes nothing
.\SteamLibraryHub.exe restore             # shows it again, asks, then does it
```

It lists what it found and asks before changing anything (Enter means no):

```text
Removing everything this tool added
-----------------------------------
  Steam account 123456789:
    Games to remove from Steam (5):
      x Battlefield 4  [EA app]
      x Fall Guys
      x Far Cry 3  [Ubisoft Connect]
      x Hades
      x The Witcher 3: Wild Hunt  [GOG]
    Collections to delete: Epic Games, GOG, Ubisoft, EA, Steam
    Your collections, kept, with only the tool's games taken out: Installed
    Library images and icons to delete: 20
    "Steam Store" notes to remove: 5 (your own notes stay)
    Not touched: 1 non-Steam game you added yourself or with another tool
  This PC:
    The tool's files to delete in C:\Users\me\AppData\Local\SteamLibraryHub: artwork-123456789.json, ea-library.json, last-sync.log, settings.json, steam-appids.json, backups of 2 syncs
  [OK] To remove: 5 games, 5 collections, 20 images, 5 notes, 7 files of the tool.

       A backup of every file that changes goes to C:\Users\me\Documents first.
    Remove all of this? [y/N]:
```

**What goes:**

- **The games the tool added**, from every launcher: every shortcut that starts `SteamLibraryHub.exe` (under any
  name, and any version of it). Shortcuts in Heroic's own format (`--direct-heroic`) go too when the tool synced
  them. Epic and GOG shortcuts made by Heroic's "Add to Steam" before your first sync go as well, because the sync
  took them over; Heroic can add them again.
- **The tool's collections:** Epic Games (or your `--collection` name), GOG, Ubisoft, EA, Emulator, Steam, and any other the tool
  made, also in older versions, plus a library shelf that shows one of them.
- **The tool's games in your own collections** (Installed, Favorites, Hidden, a "Ubisoft" or "EA" collection of
  yours...). The collections themselves are never deleted: your "Installed" collection stays, with its filter and
  your own changes, and only the tool's games (and the exclusions the sync added for them) are taken out.
- **Their library images and icons** in `config\grid`, also images you replaced yourself for these games, and Steam's
  logo position files for them.
- **The "Steam Store" notes** the tool added. A notes file that also holds your own notes keeps them.
- **The tool's folder** `%LOCALAPPDATA%\SteamLibraryHub`: your menu answers, Steam Web API key, ROM folders and
  SteamGridDB key (`settings.json`), the image records, the Steam ids, the EA library, the emulators and the
  SteamGridDB answers it remembered, `last-sync.log` and the
  backups of every sync. Every Steam account on this PC is restored (pick one with `--user`).

**What stays:**

- Your Steam games, and the non-Steam games you added yourself or with another tool (BoilR, Heroic's "Add to
  Steam" for games the tool never synced...), untouched.
- Heroic, Ubisoft Connect, the EA app, your emulators and ROMs, and every game you installed with them. Uninstall
  them from Windows Settings if you don't need them.
- The program itself, `SteamLibraryHub.exe`: delete it (and its folder) whenever you like.

**The backup.** Before changing anything, the restore copies every file it changes or deletes into one zip in your
**Documents** folder, `Steam Library Hub backup <date>.zip`, with a "How to undo.txt" inside. To undo the restore,
close Steam and copy the zip's two folders back, as that file explains; or simply run the sync again, which adds
your games back. Delete the zip once you're happy. `--no-backup` skips it.

As for the sync, Steam is closed cleanly while its files change and started again at the end (`--no-restart-steam`
stops instead). From a script, where nobody can answer the question, add `--yes`; without it nothing is changed.
Steam syncs collections and notes between your PCs, so those are restored on your other PCs too. Non-Steam games
aren't synced: on another PC where you used the tool, run the restore there as well.
