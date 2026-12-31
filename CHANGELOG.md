# Changelog

All notable changes to Steam Library Hub are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/). The version number lives only in
`src/SteamLibraryHub/SteamLibraryHub.csproj`.

## [Unreleased]

## [0.12.0] - 2026-12-31

### Added
- **Remove one launcher's games.** Choose 2 in the new start menu, or run `SteamLibraryHub.exe remove ea`, to take only
  the EA, Epic, GOG, Ubisoft Connect or emulator games out of Steam, with their collection, artwork and notes. It
  shows the list and asks first, keeps a backup, and later syncs leave that launcher out until you pick it again.
- **A start menu** that lists what the program can do: sync, remove one launcher's games, undo everything, or exit.
  Undoing everything was only reachable by typing R at the launcher question. Enter still syncs, and R still works.

### Changed
- The sync no longer creates an empty "Epic Games" collection when there are no Epic games in Steam.

## [0.11.0] - 2026-12-22

### Added
- **Ko-fi donations:** a Ko-fi button in the README and a Sponsor button on the GitHub page. Donating is optional
  and unlocks nothing: the program stays free.

### Changed
- **The program is now called Steam Library Hub everywhere:** the file is `SteamLibraryHub.exe` (it was
  `HeroicSteamSync.exe`) and its data folder is `%LOCALAPPDATA%\SteamLibraryHub`. The first run carries your settings
  over, and the first sync makes every game in Steam start with the new file, also those of launchers you didn't pick.
  After that you can delete `HeroicSteamSync.exe`. The restore also removes what the old versions left.
- The source folders, solution and namespaces have the new name too.
- **The README is now a complete user manual:** requirements, a step-by-step setup (including the "Installed"
  collection), the menu questions, playing and installing, emulator games, keeping the library up to date,
  running the sync on a schedule, updating, removing everything, privacy, limits and troubleshooting, each in its
  own section. The user guide shows the menu as it reads now.

### Fixed
- When you move or rename the program, the games keep their place in Favorites, Hidden and your own collections. Their
  id in Steam changes with the program's path, and only the artwork followed it before.

## [0.10.0] - 2026-12-19

### Added
- **Emulator games in Steam.** A new menu question (or `--roms <folder>`) lets you choose your folder of ROMs.
  Every game the tool recognises is added to Steam, for about 35 systems from the NES to the PS3, Wii U and Switch,
  and goes in a new **Emulator** collection. The system comes from the folder name (`snes`, `psx`,
  `Nintendo - Game Boy Advance`...), the file type or the file's header. A multi-disc game counts once, and PS3,
  Wii U and Xbox 360 game folders count as one game each. Names are cleaned of region and version tags.
- **Play starts the game in its emulator.** The tool finds RetroArch (with its installed cores), Dolphin, PCSX2,
  DuckStation, PPSSPP, Cemu, RPCS3, Ryujinx, Eden, Citron, Sudachi, suyu, yuzu, Azahar, Lime3DS, Citra, melonDS,
  mGBA, xemu, Xenia, Flycast, Redream, Project64, Rosalie's Mupen GUI, Mesen and Snes9x in the usual places,
  EmuDeck's, RetroBat's and LaunchBox's folders, Scoop, winget and Steam, or in a folder you name
  (`--emulators-folder`). It picks the best one for each system and starts it full screen. For a system without
  an emulator, the output says what to install.
- **Artwork and icons from SteamGridDB** for emulator games, with a free API key (`--steamgriddb-key`, or the menu
  asks). Without a key, or for games SteamGridDB doesn't have, Steam's images are used when the same title is sold
  on Steam.
- An emulator game whose file is gone from your ROM folders is removed from Steam at the next sync. Games already
  in Steam through a Steam ROM Manager shortcut aren't added twice.

### Changed
- **Only the newest release stays on GitHub.** Publishing a new version now deletes every older release and its
  tag (two were kept before).

## [0.9.0] - 2026-12-19

### Added
- **GOG games, through Heroic.** Sign in to GOG in Heroic (Log in → GOG) and your whole GOG library comes to Steam
  like your Epic games, installed or not, without GOG Galaxy: shortcuts that run through Heroic (with Heroic's own
  `heroic://launch?appName=<GOG id>&runner=gog` link, so Heroic's "Add to Steam" never adds a second one), a "GOG"
  collection, the "Installed" collection, Steam Store notes (found through GOG GamesDB), Steam's images and icon
  for games sold on Steam, and GOG's own covers, background and square icon for the others. DLC and Heroic's
  "Galaxy Common Redistributables" are left out.
- **Play on a GOG game that isn't installed** opens Heroic on its "install it?" question, with Heroic's install
  window. The console waits until Heroic has installed it, then offers to put it in "Installed" right away, as
  after an Epic install.
- **Menu choice 4: GOG games**; "All of them" is now 5. `--sources` takes `gog`. If you had picked all three
  launchers before, GOG is included too: type `1 2 3` once if you don't use GOG.
- The launcher check also checks that Heroic is signed in to GOG, and offers to open Heroic so you can sign in.
  Heroic is offered for install only once when it's needed for both Epic and GOG.
- A Steam shortcut to GOG Galaxy for a game (as BoilR and Playnite make them) counts as that game already being
  in Steam, so it isn't added twice.
- **Restore Steam as it was.** Type R at the first menu question, or run `HeroicSteamSync.exe restore`, to remove
  everything the tool added, for every launcher and every Steam account on this PC: its games, its collections (and
  its games in your own ones, which stay, such as Installed), their images and icons, its "Steam Store" notes, and its folder
  in `%LOCALAPPDATA%\HeroicSteamSync` (settings, records, the log and the sync backups). Your own non-Steam games,
  collections and notes stay, and so do the launchers and installed games. It shows what it found and asks first;
  a zip in Documents keeps every file it changes or deletes. Options: `--dry-run`, `--yes`, `--no-backup`.

### Changed
- With two launchers' copies of a game (every copy), the GOG copy gets the store in its name (`Hades (GOG)`), so
  no shortcut an earlier sync made is renamed. With "one copy", GOG comes after Epic, Ubisoft Connect and the EA app.

## [0.8.3] - 2026-12-18

### Added
- **Games installed from Steam join "Installed" right away.** After an Epic game is installed from Play in Steam,
  the console offers to put it in your dynamic "Installed" collection now: Steam closes and starts again (about
  20 seconds), then you press Play. Steam keeps collections in memory while it's open, so this needs the restart.
  Installs and uninstalls done in Heroic, the EA app or Ubisoft Connect still move at the next sync.

## [0.8.2] - 2026-12-18

### Fixed
- **The "Steam" collection is no longer empty.** Steam lists nothing in a dynamic collection whose filter is empty,
  so the collection now filters on the type "Games" (and still takes every shortcut out). The next sync repairs
  the collection made by 0.8.0.

### Changed
- **Choose where an Epic game is installed in a folder window.** Pressing Play on an Epic game that isn't installed
  opens the Windows folder window, with Heroic's folder selected. If you close it, the console asks as before, and
  you can cancel with Q.

## [0.8.1] - 2026-12-18

### Fixed
- **EA app games start again.** Since 0.7 the Steam shortcuts passed the game's offer id to the EA app, which reads
  that link as content ids: it didn't find the game and showed its "Removed games" list instead of starting it.
  Shortcuts now use the game's content ids. Shortcuts made by 0.7 and 0.8 are fixed when you press Play, and
  rewritten on the next sync. Pressing Play on an EA game that isn't installed now goes straight to its download
  in the EA app (with 0.8.0 the EA app opened but didn't find the game).

## [0.8.0] - 2026-12-17

### Added
- **"Steam" collection:** only the games of your Steam account, without any non-Steam shortcut. It's a dynamic
  collection, so Steam games you buy later appear by themselves; shortcuts are taken out again on every sync.
  `--no-steam-collection` turns it off.
- **Launcher check before every sync:** the exe checks that the launchers you picked are installed and signed in.
  When started by hand, it offers to install a missing one with winget (or opens its download page) and to open it
  so you can sign in, with the steps to follow. A launcher you don't set up is skipped for that sync.
- **Game icons:** games found on Steam get Steam's own icon in the library list, instead of the blank one.
  An icon you set yourself is kept. `--no-icons` turns it off.

### Changed
- Clearer console: sections ("Reading your game libraries", "What changes in Steam", "Updating Steam"), [OK] and
  [!!] marks in colour, plain-language menu questions, and a one-line summary of what changed.

### Fixed
- **Steam Store notes now follow Steam's own format:** the shortcut's name is stored in the file (`shortcut_name`),
  as Steam writes it, and names with ™, ® or accented letters get the file name Steam looks for. Old files under
  the wrong name are removed.
- Steam is closed while the notes are written, so an open Steam can't write its old copy back over them.

## [0.7.1] - 2026-12-17

### Fixed
- Ubisoft Connect and EA app games whose Steam version has no library images (older games such as Rayman Origins)
  get the launcher's own cover, instead of "404 (Not Found)" and an empty tile.

## [0.7.0] - 2026-12-16

### Added
- **All the games you own on Ubisoft Connect and the EA app** are synced, not only the installed ones, without asking
  for your sign-in. Play on a not-installed game asks its launcher to install it.
- **"Ubisoft" and "EA" collections.** If you already have a collection with that name, the games are added to it.
- Games not sold on Steam get the launcher's own cover.
- Every synced game now gets a **Steam Store** note, not only the games found on Steam: a game whose Steam page
  isn't found links to the Steam Store search for its title, and the next sync that finds it switches to the page link.

### Changed
- `--prune` removes Ubisoft Connect and EA app shortcuts when the game left your library, no longer when it is only
  uninstalled, and never when the library couldn't be read.
- The EA app's download folder is also read from its machine-wide settings.
- The project is now called **Steam Library Hub** (SLH). The program is still `HeroicSteamSync.exe`,
  so the Steam shortcuts you already synced keep working.
- Repository prepared for public release: documentation split into `docs/`, anonymized test fixtures,
  contributing guide, security policy, issue and pull request templates, and a CI workflow for pull requests.

## [0.6.0] - 2026-12-16

### Added
- A **sync menu** before every sync started by hand: pick Ubisoft Connect, the EA app, Epic Games or all of them,
  then choose between one copy of each game (skipping games you own on Steam) or every copy.
  Answers are remembered in `settings.json`; `--sources`, `--one-copy`, `--all-copies` and `--no-menu` answer it
  from the command line.
- **Ubisoft Connect and EA app** games installed on the PC are added, and started through their launcher with
  `uplay://` and `origin2://` links while the tool keeps Steam's "Playing" status.
- Epic games run by Ubisoft Connect or the EA app open their launcher through `legendary --ubisoft` / `--origin`.
- Steam ownership is read from `localconfig.vdf` and `libraryfolders.vdf`, or from the Steam Web API with a key.
- When two launchers have the same game, the second copy is named with its store, so Steam ids don't collide.

### Changed
- Apps in the Epic library (such as Discord) are left out, and shortcuts an earlier sync made for them are removed.
  `--include-apps` keeps them.
- The version shown in the usage text, the log and the User-Agent comes from the csproj only.

### Fixed
- Steam is started again even when a sync step fails after Steam was closed.
- The Ctrl+C handler of the installer is removed on every exit path.

## [0.5.0] - 2026-12-13

### Added
- **Steam Store notes:** every Epic game also sold on Steam gets a note with its Steam Store link (found through
  GOG GamesDB, then an exact Steam Store search; results cached). Your own notes are kept.
- CI runs the published exe end to end on Windows.

### Changed
- Steam is closed cleanly and restarted by default, so a plain double-click syncs. The window waits for Enter and
  the output is saved to `last-sync.log`.
- Only the "Epic Games" collection is kept; the "Installed" / "Not installed" collections from 0.2–0.4 are removed.

## [0.4.0] - 2026-12-12

### Changed
- Every run is a full sync: games already in Steam get their current Epic title, program, folder, launch options,
  overlay and controller switches re-applied. Hidden flags, last played time and other fields stay.
- Images are checked on every run: missing or outdated ones are downloaded, ones you replaced in Steam are kept.
  `--redownload-images` forces a fresh download.

## [0.3.0] - 2026-12-11

### Added
- Not-installed Epic games are kept out of your dynamic "Installed" collection, and come back once installed.
  `--keep-uninstalled-in-installed` opts out; `--hide-uninstalled-in` applies the same to other collections.

## [0.2.1] - 2026-12-11

### Changed
- Releases: only the two newest are kept, and builds are no longer stored as Actions artifacts.

## [0.2.0] - 2026-12-11

### Added
- First release: every game in the Epic library (through Heroic) is added to Steam, not-installed games can be
  installed from Steam with Heroic's `legendary.exe`, and a GitHub Actions workflow builds, tests and releases.

[Unreleased]: https://github.com/adaddariodev/steam-library-hub/compare/v0.7.1...HEAD
[0.7.1]: https://github.com/adaddariodev/steam-library-hub/releases/tag/v0.7.1
[0.7.0]: https://github.com/adaddariodev/steam-library-hub/releases/tag/v0.7.0
[0.6.0]: https://github.com/adaddariodev/steam-library-hub/releases/tag/v0.6.0
