<div align="center">

# Steam Library Hub

**Your Epic Games, GOG, Ubisoft Connect and EA app games, and your emulator games, in your Steam library.**
Install and play them from Steam, without the Epic Games Launcher or GOG Galaxy.

[![SLH](https://img.shields.io/badge/SLH-Steam%20Library%20Hub-1B2F4D?labelColor=0E1A2B&color=3B82F6)](https://github.com/adaddariodev/steam-library-hub)
[![Build and release](https://github.com/adaddariodev/steam-library-hub/actions/workflows/release.yml/badge.svg)](https://github.com/adaddariodev/steam-library-hub/actions/workflows/release.yml)
[![Latest release](https://img.shields.io/github/v/release/adaddariodev/steam-library-hub?label=download&sort=semver)](https://github.com/adaddariodev/steam-library-hub/releases/latest)
![Platform: Windows](https://img.shields.io/badge/platform-Windows-0078D6?logo=windows)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

[Quick start](#quick-start) ·
[User guide](docs/user-guide.md) ·
[Command reference](docs/command-reference.md) ·
[How it works](docs/how-it-works.md) ·
[Troubleshooting](docs/troubleshooting.md)

</div>

---

**Steam Library Hub** (SLH) puts the games you own on **Epic Games**, **GOG**, **Ubisoft Connect** and the **EA app**
into your **Steam** library, installed or not, so you can browse, install and play everything from one place. For
Epic and GOG it uses [Heroic Games Launcher](https://heroicgameslauncher.com) (open source, with
[Legendary](https://github.com/legendary-gl/legendary) and [gogdl](https://github.com/Heroic-Games-Launcher/heroic-gogdl)
inside), so you don't need the Epic Games Launcher or GOG Galaxy.

It can also add the games in your folder of ROMs, each one started in its emulator (RetroArch, Dolphin, PCSX2,
DuckStation, PPSSPP and more).

It's one small `.exe` (`HeroicSteamSync.exe`) with no .NET install needed. You run it whenever your libraries
change; it adds what's new and keeps everything up to date.

## Features

### Your games in Steam

- 🎮 **Every game you own** on Epic, GOG, Ubisoft Connect and the EA app shows up in your Steam library, installed or
  not. DLC and apps (such as Discord) are left out.
- 🖼️ **Looks like a Steam game:** cover, wide header, background (hero) and logo artwork, plus Steam's own small
  icon in the library list. Games sold on Steam use Steam's images; the others use their launcher's cover (GOG
  games also get GOG's background and square icon).
- 🔗 **Steam Store link:** every game gets a note in its **Notes** panel (right side of the game's page) with the
  link to the same game on the Steam Store, or a Steam Store search when it isn't sold there.
- 🧮 **One copy or every copy:** skip the games you already own on Steam and keep one copy of a game you own in
  several launchers, or add every copy (the second one is named with its store).
- 🕹️ **Emulator games (optional):** choose your folder of ROMs and every game the tool recognises, for about 35
  systems from the NES to the PS3 and the Switch, is added with SteamGridDB artwork and icons, in an **Emulator**
  collection. **Play** starts it in the emulator found on your PC. See [Emulator games](docs/user-guide.md#emulator-games).

### Collections, kept up to date on every sync

| Collection | What's in it |
|---|---|
| **Epic Games** | All your Epic games |
| **GOG** | All your GOG games. If you already have a collection with that name, they are added to it |
| **Ubisoft** / **EA** | Your Ubisoft Connect / EA app games. If you already have a collection with that name, they are added to it |
| **Emulator** | Your emulator games, when you turn them on |
| **Steam** | Only the games of your Steam account, with every non-Steam game taken out. New Steam purchases appear by themselves |
| **Installed** (your own dynamic collection) | Only the games really installed. Steam counts every non-Steam game as installed; this fixes it. An Epic or GOG game you install from Steam joins it right away |

### Install and play from Steam

- ⬇️ **Epic games install from Steam:** press **Play** on a game you haven't installed. A folder window lets you
  choose where it goes (Heroic's folder is already selected), then it downloads in a console window with a progress
  bar and offers to install what the game needs (such as Visual C++).
- ✅ **Straight into "Installed":** when the download ends, the tool offers to put the game in your **Installed**
  collection right away. Steam restarts for this (about 20 seconds), then you press Play.
- 🟣 **GOG games install through Heroic:** press **Play** on a GOG game you haven't installed and Heroic opens
  on its "install it?" question. The console waits for the download to end, then offers to put the game in
  **Installed** right away, like for Epic games.
- 🧩 **Ubisoft Connect and EA app games** open their own launcher, which starts them or goes straight to their
  install.
- ▶️ **Steam overlay, Steam Input and "Playing" status** for your friends, for every game.

### Easy to run, safe to repeat

- 🧭 **A short menu** asks which launchers to sync and whether to skip the games you already own on Steam. Enter
  keeps your last answers.
- 🛠️ **Launcher check:** before syncing it checks that Heroic (signed in to Epic and to GOG), Ubisoft Connect and
  the EA app are installed and signed in. If one is missing it offers to install it (with winget, Windows' own installer) and to open it so you
  can sign in, with the steps to follow.
- 📋 **Clear output:** each step in its own section with [OK] and [!!] marks, a summary of what changed, and the
  same text saved to `%LOCALAPPDATA%\HeroicSteamSync\last-sync.log`.
- ♻️ **Safe to re-run:** every sync is a full sync that only writes what's out of date. Steam is closed cleanly and
  started again, the game list is backed up before every change, and your own changes (hidden games, artwork or
  icons you replaced, your own notes) are kept. `--dry-run` shows what would change without changing anything.
- 🧹 **Undo everything:** type **R** in the menu (or run `HeroicSteamSync.exe restore`) to take out of Steam every
  game, collection, image and note the tool added, for every launcher, and delete its own files from your PC.
  Your own games, collections and notes stay, and a zip in Documents keeps what was removed
  ([details](docs/user-guide.md#removing-everything-steam-as-it-was)).

## What you need

| To sync | You need on this PC | You don't need |
|---|---|---|
| **Epic games** | Heroic Games Launcher, signed in to Epic Games | The Epic Games Launcher |
| **GOG games** | Heroic Games Launcher, signed in to GOG | GOG Galaxy |
| **Ubisoft Connect games** | Ubisoft Connect, signed in once on this PC | |
| **EA app games** | The EA app, signed in, with your Library opened once | |
| **Emulator games** | Your games in a folder, with a folder per system, and the emulators that play them | Steam ROM Manager. A SteamGridDB API key is free and optional, for their artwork |
| **Everything** | Steam, Windows 10 or 11 | .NET or any other runtime |

The launchers must stay installed: their games start through them. You don't have to open them before playing,
and Heroic should even stay **closed**, or the Steam overlay and controller support don't attach to Epic and GOG games. The tool's launcher check helps you
set all this up on the first run.

## Limits

These come from Steam itself, so no tool can change them:

- **Hours and achievements** on your Steam profile are recorded only for games you bought on Steam.
- **Steam's download page** doesn't show these downloads: Epic downloads show in a console window, GOG downloads
  in Heroic, Ubisoft and EA downloads in their own launcher.
- **Steam's built-in "installed" filter** (left panel, *Ready to play*) shows every non-Steam game as installed.
  Use your **Installed** collection instead (see [the user guide](docs/user-guide.md#installed-or-not-how-it-appears-in-steam)).
- **Collections change only while Steam is closed:** Steam keeps them in memory and overwrites the file when it
  closes. That's why the sync, and the "Installed" update after an install, restart Steam. Games installed or
  uninstalled in Heroic, the EA app or Ubisoft Connect move in or out of **Installed** at the next sync.
- Games bought on Epic that run through Ubisoft Connect or the EA app also need that launcher installed.
- **GOG games installed with GOG Galaxy** aren't known to Heroic, so they count as not installed. In Heroic, open
  the game and choose **Import game** to use the copy you have. A Steam shortcut that you or another tool made to
  GOG Galaxy for a game is kept, and the game isn't added a second time.

## Quick start

> **Shortcut:** you can skip steps 1 and 1b. On every sync started by hand, the exe checks the launchers you picked
> and offers to install what's missing (with winget, Windows' own installer) and to open each launcher so you can
> sign in. The steps below say what it checks.

### 1. Install and prepare Heroic

1. Install Heroic Games Launcher for Windows from <https://heroicgameslauncher.com>.
2. Open Heroic, go to **Log in → Epic Games**, and sign in. For your GOG games, also go to **Log in → GOG** and
   sign in (one of the two is enough).
3. Wait until your library appears in Heroic. This writes the library lists the tool reads
   (`%APPDATA%\heroic\store_cache\legendary_library.json` for Epic, `gog_library.json` next to it for GOG).
4. Optional: in Heroic's **Settings → General**, set **Default installation path**. The folder window that opens
   when you install a game from Steam starts there (Heroic's own default is `%USERPROFILE%\Games\Heroic`).
5. **Close Heroic** (also from the system tray). See [why](docs/user-guide.md#playing-and-installing-from-steam).

You don't need to install games from Heroic: the tool can do that from Steam. You don't need the Epic Games
Launcher or GOG Galaxy either: Heroic replaces them. Without Heroic, Epic and GOG games are skipped.

### 1b. Ubisoft Connect and EA app (only if you want their games)

The tool reads what these launchers keep on your PC, and their games start through them, so keep them installed:

1. **Ubisoft Connect:** install it and sign in once on this PC. It then keeps your library in its local cache,
   which the tool reads.
2. **EA app:** install it, sign in, and open your **Library** once, until your games appear. The EA app writes them
   to its log, and the tool remembers what it found. Open the Library again after you buy a new EA game, then sync.
3. You can close both launchers before syncing; Play in Steam opens them when needed.

Games you bought on Epic that run through Ubisoft Connect or the EA app also need that launcher installed.
If you skip this step, the sync just adds the installed games it finds for that launcher, or none.

### 1c. Emulator games (only if you want them)

1. Keep your games in one folder with a folder per system, named as emulator front-ends do: `snes`, `psx`, `ps2`,
   `gc`, `switch`... (full names like `PlayStation 2` work too). See [how to lay it out](docs/user-guide.md#how-to-lay-out-the-rom-folder).
2. Install the emulators: RetroArch with the cores you need (*Main Menu → Load Core → Download a Core*), or
   standalone ones such as Dolphin, PCSX2, DuckStation, PPSSPP, Cemu, RPCS3 or Ryujinx. The tool finds them in the
   usual places; for any other folder it asks you.
3. Optional, for their artwork: get a free API key from <https://www.steamgriddb.com/profile/preferences/api>
   (sign in with Steam). The menu asks for it.

The tool doesn't download games or BIOS files: use copies of games you own.

### 2. Download the tool

1. Open the [**Releases** page](https://github.com/adaddariodev/steam-library-hub/releases/latest) and download the latest `HeroicSteamSync-<version>-win-x64.exe`.
2. Create a permanent folder, for example `%LOCALAPPDATA%\HeroicSteamSync`
   (`C:\Users\<you>\AppData\Local\HeroicSteamSync`), and put the exe there. Renaming it to
   `HeroicSteamSync.exe` is fine.

> **The folder matters.** Every Epic and GOG shortcut in Steam runs this exe from this exact path. Don't leave it in
> Downloads. If you move it later, run the sync again from the new place: the shortcuts are updated
> automatically.

Windows SmartScreen may warn the first time, because the exe is not code-signed. Choose **More info → Run anyway**.

### 3. First sync

**Double-click `HeroicSteamSync.exe`** and answer the questions of the [menu](docs/user-guide.md#the-sync-menu) by typing a
number and pressing Enter (Enter alone keeps the choice shown in brackets). It then checks your launchers and helps
you set up any that's missing (see the shortcut above). If Steam is open, the tool closes it
cleanly, syncs, and starts it again. The window stays open at the end until you press Enter, so you can read what it did, and the
same output is saved to `%LOCALAPPDATA%\HeroicSteamSync\last-sync.log`.

From a terminal you can also preview first:

```powershell
.\HeroicSteamSync.exe --dry-run   # shows what would change; changes nothing
.\HeroicSteamSync.exe             # does it
```

Steam then shows all your Epic games under **Library → Collections → Epic Games**, your GOG games under **GOG**,
your Ubisoft and EA games under **Ubisoft** and **EA**, your emulator games under **Emulator**, your own Steam games under **Steam**, your **Installed** collection contains only the
games that are really installed, and every game has a **Steam Store** note with a link to
its Steam Store page on its page.

> **Your "Installed" collection.** Steam counts every non-Steam game as installed, so a dynamic collection with the
> *installed* filter would list all your Epic games. On every sync the tool takes the not-installed ones out of it,
> exactly as if you removed them by hand (right-click → *Remove from Installed*), and puts them back once they are
> installed. An Epic or GOG game you install from Steam is put back right away (the tool asks first, because Steam has to
> restart). It does this by default for every **dynamic** collection named `Installed` (any capitalisation).
> If you don't have one, create it in Steam (**Collections → New dynamic collection**, filter **Installed**, name
> it `Installed`) and sync again.

### 4. Updating the tool

Download the new exe from Releases and replace the old one **in the same folder, with the same name**. If the path
stays the same, the Steam shortcuts keep working without a new sync.

## Documentation

| Guide | What's inside |
|---|---|
| [User guide](docs/user-guide.md) | Running the sync, the menu, GOG, Ubisoft Connect and EA app, emulator games, installing and playing from Steam, collections, Steam Store notes, removing everything |
| [Command reference](docs/command-reference.md) | Every command and option |
| [How it works](docs/how-it-works.md) | The sync step by step, what a shortcut contains, the source layout, what it changes on your PC and how to undo it |
| [Troubleshooting](docs/troubleshooting.md) | Common problems and the known limits |
| [Building and releasing](docs/building.md) | Building from source, tests, CI and releases |
| [Changelog](CHANGELOG.md) | What changed in each version |

## Contributing

Bug reports, ideas and pull requests are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) first, and
report security problems privately as described in [SECURITY.md](SECURITY.md).

## Credits and license

Released under the [MIT License](LICENSE).

- [BoilR](https://github.com/PhilipK/BoilR) (MIT/Apache-2.0, © Philip Kristoffersen): the binary `shortcuts.vdf`
  handling, Steam path and user discovery, the clean `steam -shutdown` restart, the collections format and the
  Ubisoft Connect game discovery are ported from it. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- [Steam ROM Manager](https://github.com/SteamGridDB/steam-rom-manager): the collection `version` handling follows it,
  and the emulators' command lines follow its emulator presets.
- [SteamGridDB](https://www.steamgriddb.com): artwork and icons of emulator games, through its public API.
- [NSGTT](https://github.com/Phalk/nsgtt-non-steam-game-time-tracker) (file naming of notes for non-Steam games) and
  [SteamyNotes](https://github.com/pengd0t/SteamyNotes) (note layout and link markup): the Steam Store notes follow them.
- [GOG GamesDB](https://gamesdb.gog.com) links Epic and GOG games to their Steam versions.
- [Heroic Games Launcher](https://github.com/Heroic-Games-Launcher/HeroicGamesLauncher) and
  [Legendary](https://github.com/legendary-gl/legendary): the shortcut format (Epic and GOG), image conventions and install
  arguments match theirs. No code from Heroic, Legendary or Steam ROM Manager is included; Heroic's bundled
  `legendary.exe` is run as a separate program.

> [!NOTE]
> Steam Library Hub is an independent project. It is not affiliated with, endorsed by or sponsored by Valve,
> Epic Games, GOG, Ubisoft, Electronic Arts, the Heroic Games Launcher project, SteamGridDB, any console maker or
> any emulator project. All product names, logos and
> trademarks belong to their owners.
