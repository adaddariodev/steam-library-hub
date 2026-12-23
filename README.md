<div align="center">

# Steam Library Hub

**All your PC games in one Steam library.**
Your Epic Games, GOG, Ubisoft Connect and EA app games, and your emulator games, installed or not,
browsed, installed and played from Steam.

[![SLH](https://img.shields.io/badge/SLH-Steam%20Library%20Hub-1B2F4D?labelColor=0E1A2B&color=3B82F6)](https://github.com/adaddariodev/steam-library-hub)
[![Build and release](https://github.com/adaddariodev/steam-library-hub/actions/workflows/release.yml/badge.svg)](https://github.com/adaddariodev/steam-library-hub/actions/workflows/release.yml)
[![Latest release](https://img.shields.io/github/v/release/adaddariodev/steam-library-hub?label=download&sort=semver)](https://github.com/adaddariodev/steam-library-hub/releases/latest)
![Platform: Windows](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?logo=windows)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

[**Download**](https://github.com/adaddariodev/steam-library-hub/releases/latest) ·
[Quick start](#quick-start) ·
[User guide](docs/user-guide.md) ·
[Command reference](docs/command-reference.md) ·
[Troubleshooting](docs/troubleshooting.md)

[![Support me on Ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/adaddariodev)

</div>

---

**Steam Library Hub** (SLH) is a small Windows program that adds the games you own on other stores to your
**Steam** library, so you can see, install and play all of them from one place:

| Store or source | How the games get to Steam | Launcher you need |
|---|---|---|
| **Epic Games** | Through [Heroic Games Launcher](https://heroicgameslauncher.com) (free and open source) | Heroic, not the Epic Games Launcher |
| **GOG** | Through Heroic Games Launcher | Heroic, not GOG Galaxy |
| **Ubisoft Connect** | Read from Ubisoft Connect's files on your PC | Ubisoft Connect |
| **EA app** | Read from the EA app's files on your PC | EA app |
| **Emulator games** (optional) | Found in your folder of ROMs, for 37 systems from the NES to the PS3 and the Switch | The emulators that play them (RetroArch, Dolphin, PCSX2...) |

It is one `.exe` file (`SteamLibraryHub.exe`) that needs no installation and no .NET runtime. You run it once to
add your games, then again whenever your libraries change: each run adds what's new and brings everything else up
to date.

## Contents

- [Features](#features)
- [Requirements](#requirements)
- [Quick start](#quick-start)
- [Step-by-step setup](#step-by-step-setup)
  - [1. Download the program](#1-download-the-program)
  - [2. Prepare your launchers](#2-prepare-your-launchers)
  - [3. Create your "Installed" collection in Steam](#3-create-your-installed-collection-in-steam)
  - [4. Run your first sync](#4-run-your-first-sync)
- [The sync menu](#the-sync-menu)
- [Your games in Steam](#your-games-in-steam)
- [Playing and installing games](#playing-and-installing-games)
- [Emulator games](#emulator-games)
- [Keeping your library up to date](#keeping-your-library-up-to-date)
- [Command line](#command-line)
- [Updating the program](#updating-the-program)
- [Removing one launcher's games](#removing-one-launchers-games)
- [Removing everything](#removing-everything)
- [Privacy and what the program changes](#privacy-and-what-the-program-changes)
- [Known limits](#known-limits)
- [Troubleshooting](#troubleshooting)
- [Documentation](#documentation)
- [Contributing, credits and license](#contributing-credits-and-license)

## Features

**Your whole library in Steam**

- Every game you own on Epic, GOG, Ubisoft Connect and the EA app appears in Steam, **installed or not**. DLC and
  apps (such as Discord) are left out.
- Games look like real Steam games: cover, wide header, background and logo artwork, plus the small icon in the
  library list. Games also sold on Steam use Steam's own images; the others use their store's artwork.
- Every store game gets a **Steam Store link** in its Notes panel: its page on the Steam Store, or a Steam Store
  search when it isn't sold there.
- You choose whether to add **every copy** of a game you own in several places, or **one copy only**, skipping
  the games you already own on Steam.

**Organised in collections, kept up to date**

- Ready-made **Epic Games**, **GOG**, **Ubisoft**, **EA**, **Emulator** and **Steam** collections.
- Your own **Installed** collection shows only the games that are really installed, which Steam can't do by
  itself for non-Steam games.

**Install and play from Steam**

- **Play** on an Epic game that isn't installed downloads it, in a console window with a progress bar.
- **Play** on a GOG game that isn't installed opens Heroic's install window for it.
- Ubisoft Connect and EA app games open their own launcher, which starts or installs them.
- The **Steam overlay**, **Steam Input** (controller support) and your **"Playing"** status work for every game.

**Easy and safe**

- A short menu that remembers your answers: press Enter to reuse them.
- A **launcher check** that offers to install and open any launcher that's missing or signed out.
- `--dry-run` previews every change. Steam's files are backed up before every change, and your own edits in Steam
  (hidden games, replaced artwork, your notes) are kept.
- Changed your mind about one store? The menu can take **only that launcher's games** out of Steam again.
- **Undo everything** in the menu removes all the program added and leaves Steam as it was.

## Requirements

| You need | Details |
|---|---|
| **Windows 10 or 11, 64-bit** | No .NET or other runtime is needed |
| **Steam** | Installed and signed in at least once on this PC |
| **For Epic Games games** | Heroic Games Launcher, signed in to Epic Games. You don't need the Epic Games Launcher |
| **For GOG games** | Heroic Games Launcher, signed in to GOG. You don't need GOG Galaxy |
| **For Ubisoft Connect games** | Ubisoft Connect, signed in once on this PC |
| **For EA app games** | The EA app, signed in, with your **Library** page opened once |
| **For emulator games** | Your games in a folder, with a subfolder per system, and the emulators to play them. A free SteamGridDB API key is optional, for their artwork |

You only need the launchers of the stores you want to sync. **Keep them installed:** the games are started through
them, but you don't need to open them before playing.

## Quick start

1. **Download** `SteamLibraryHub-<version>-win-x64.exe` from the
   [latest release](https://github.com/adaddariodev/steam-library-hub/releases/latest).
2. **Move it to a permanent folder**, such as `%LOCALAPPDATA%\SteamLibraryHub`, not Downloads. Steam starts your
   games through this file, so it must stay where it is.
3. **Double-click it** and answer the menu (or just press Enter to accept the suggested answers).
4. If a launcher is missing or signed out, say **Y** and follow the steps it shows.
5. Wait for **"All done"**. If Steam was open, it restarts by itself. Your games are under **Library →
   Collections**.

The rest of this page explains each step and everything you can do afterwards.

## Step-by-step setup

### 1. Download the program

1. Open the [**Releases** page](https://github.com/adaddariodev/steam-library-hub/releases/latest) and download
   `SteamLibraryHub-<version>-win-x64.exe`. Only the newest release is kept there.
2. Create a permanent folder for it, for example `%LOCALAPPDATA%\SteamLibraryHub`
   (`C:\Users\<you>\AppData\Local\SteamLibraryHub`), and move the file there. You can rename it to
   `SteamLibraryHub.exe`.

> [!IMPORTANT]
> **The folder matters.** Every game the program adds to Steam starts through this `.exe`, at this exact path.
> If you delete or move it, those games stop starting. If you do move it, run the sync once from the new place
> and every shortcut is updated. The program warns you if it is run from Downloads or a temporary folder.

The first time you open it, **Windows SmartScreen** may show "Windows protected your PC", because the program
isn't code-signed. Choose **More info → Run anyway**.

### 2. Prepare your launchers

> [!TIP]
> You can skip this step. Every time you run the sync by hand, the program checks the launchers you picked. If
> one isn't installed, it offers to install it with **winget** (Windows' own app installer), or opens its download
> page. If one isn't signed in, it offers to open it and tells you what to do. The steps below are what it checks.

#### Epic Games and GOG: Heroic Games Launcher

1. Install **Heroic Games Launcher** for Windows from <https://heroicgameslauncher.com>.
2. Open Heroic and sign in: **Log in → Epic Games** for your Epic games, **Log in → GOG** for your GOG games, or
   both.
3. Wait until your games appear in Heroic's library. Heroic then saves the library list the program reads.
4. *Optional:* in Heroic, **Settings → General → Default installation path** sets the folder suggested when you
   install an Epic game from Steam (Heroic's default is `%USERPROFILE%\Games\Heroic`).
5. **Close Heroic**, including from the system tray next to the clock. Heroic must be closed when you press Play
   in Steam (see [why](#playing-and-installing-games)).

You don't need to install any game from Heroic: you can install them from Steam later.

#### Ubisoft Connect

Install Ubisoft Connect and **sign in once** on this PC. It keeps your library in a local cache, which the program
reads. You can close it afterwards.

#### EA app

Install the EA app, sign in, and open your **Library** once, until your games appear. The EA app writes your games
to its log file, and the program remembers what it finds there. After buying a new EA game, open the Library
again before you sync. You can close the EA app afterwards.

> [!NOTE]
> The program never asks for your Ubisoft, EA, Epic or GOG password and never reads your sign-in files. If it
> can't read a launcher's library, it adds only that launcher's installed games and tells you so.

#### Emulator games

See [Emulator games](#emulator-games). They're optional and off until you turn them on in the menu.

### 3. Create your "Installed" collection in Steam

Steam counts every non-Steam game as installed, so its own "installed" filter would list all your games. The
program fixes this in a **dynamic** Steam collection named **Installed**, which you create once:

1. In Steam's **Library**, open your **Collections** and choose **Create new collection → Create dynamic
   collection**.
2. Tick the filter **Installed** (under *Play state*), name the collection `Installed` and save it.

On every sync the program takes the games that aren't installed out of it, and puts them back once they're
installed. Any capitalisation of the name works. If you skip this step, the sync reminds you with a tip at the end.

### 4. Run your first sync

**Double-click `SteamLibraryHub.exe`.** A console window opens and:

1. **Asks the [menu](#the-sync-menu) questions.** Type a number and press Enter. Enter alone keeps the answer
   shown in brackets.
2. **Checks your launchers** and helps you set up any that's missing or signed out.
3. **Reads your libraries** and looks up each game on the Steam Store (the first time this takes a while; the
   answers are remembered).
4. **Shows what changes** in Steam: new games, updated games and removed games.
5. **Updates Steam.** If Steam is open, the program closes it cleanly, writes the changes and starts it again.

The window stays open until you press Enter, so you can read what was done. The same text is saved in
`%LOCALAPPDATA%\SteamLibraryHub\last-sync.log`.

To preview the changes first, run it from a terminal (PowerShell) with `--dry-run`:

```powershell
cd "$env:LOCALAPPDATA\SteamLibraryHub"
.\SteamLibraryHub.exe --dry-run   # shows what would change in Steam; changes nothing
.\SteamLibraryHub.exe             # does it
```

A typical first run ends like this:

```text
What changes in Steam
---------------------
  New games (3):
    + SKULL AND BONES™  [Ubisoft Connect]  (not installed yet)
    + Hades  (not installed yet)
    + Hades (GOG)  [GOG]  (not installed yet)
  [OK] 3 new, 0 updated, 0 removed, 219 already up to date.

Updating Steam
--------------
  [OK] Images: 4 downloaded, 648 already up to date.
       Closing Steam while its files are updated. It starts again by itself at the end...
  [OK] Games saved to Steam.
  [OK] Collections updated.
       Starting Steam again...

  [OK] All done. Your games are in Steam.
```

## The sync menu

When you start the program by hand, it first asks what you want to do:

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

- **1** (or just Enter) syncs, and asks the questions below.
- **2** [removes one launcher's games](#removing-one-launchers-games).
- **3** [removes everything](#removing-everything) the program added.

The sync then asks up to three questions. Your answers are saved, so next time you can just press Enter.

**1. Which games do you want in Steam?**

```text
  1. Ubisoft Connect games
  2. EA app games
  3. Epic Games games (through Heroic)
  4. GOG games (through Heroic)
  5. All of them

  Type one or more numbers (for example 1 3) and press Enter.
```

- Type one or more numbers: `1 3`, `1,3` and `13` all mean Ubisoft Connect and Epic. The first time, the
  suggested answer is `5` (all of them).
- A launcher you don't pick is **left as it is**: its games aren't added, and the ones an earlier sync added stay
  untouched.
- To take a launcher's games out of Steam, use [choice 2 of the first menu](#removing-one-launchers-games).

**2. Games you own more than once**

```text
  1. Skip games I already have on Steam, and add each game only once
  2. Add every copy, from every launcher
```

- **Option 2** (the default) adds every copy. When you own a game in two launchers, the second copy gets its
  store in its name, such as `Far Cry 3 (Ubisoft Connect)`.
- **Option 1** leaves out games you already own on Steam, and keeps one copy of a game you own in several
  launchers. It prefers a shortcut you already had, then an installed copy, then a copy an earlier sync added, then
  Epic, Ubisoft Connect, the EA app and GOG, in that order. A copy that an earlier sync had added is removed (Steam's files are backed up first).

> [!TIP]
> On its own, the program only knows the Steam games **installed or played on this PC**. For option 1 to know
> your whole Steam library, give it a free **Steam Web API key**: open <https://steamcommunity.com/dev/apikey>
> while signed in to Steam, enter any domain name (for example `localhost`), and paste the key when the menu asks
> for it. It is saved in `settings.json`, in plain text.

**3. Emulator games**

Choose whether to add the games from your folder of ROMs. See [Emulator games](#emulator-games).

The menu is skipped when the program is run with `--no-menu`, from a script, or from a scheduled task: it then
uses your last answers. Command-line options can also answer the questions (see [Command line](#command-line)).

## Your games in Steam

### Collections

The program creates and updates these collections on every sync. You'll find them under **Library →
Collections**.

| Collection | What's in it |
|---|---|
| **Epic Games** | All your Epic games |
| **GOG** | All your GOG games |
| **Ubisoft** | Your Ubisoft Connect games |
| **EA** | Your EA app games |
| **Emulator** | Your emulator games, when you turn them on |
| **Steam** | Only the games of your Steam account, with every non-Steam game taken out. Games you buy on Steam later appear in it by themselves |
| **Installed** *(the one you create)* | Only the games that are really installed, from Steam and every other launcher |

- If you already have a normal collection named **GOG**, **Ubisoft**, **EA** or **Emulator**, the games are added
  to it and nothing in it is removed.
- An Ubisoft or EA game bought on Epic counts as an Epic game, so it's in **Epic Games**.

### Artwork, icons and Steam Store notes

- **Artwork:** for games also sold on Steam, Steam's own cover, header, background and logo. Otherwise the store's
  artwork (GOG games also get GOG's background and square icon), or SteamGridDB's for emulator games.
- **Icons:** the small icon Steam uses for the same game in the library list. GOG games not sold on Steam get
  GOG's square icon, and emulator games get SteamGridDB's.
- **Steam Store note** (not for emulator games): open a game's page and look at the **Notes** panel on the right. It has a link to the game
  on the Steam Store, or to a Steam Store search for its title when the game isn't sold on Steam (or is named
  differently there).
- **Your changes are kept:** artwork or icons you replace in Steam, games you hide, and notes you write yourself
  aren't overwritten by later syncs.

## Playing and installing games

| Game | When it's installed | When it isn't installed yet |
|---|---|---|
| **Epic Games** | Play starts it through Heroic, in the background | A console window downloads it (see below) |
| **GOG** | Play starts it through Heroic, in the background | Heroic opens and asks whether to install it |
| **Ubisoft Connect** | Ubisoft Connect opens and starts it | Ubisoft Connect opens the game's install page |
| **EA app** | The EA app opens and starts it | The EA app is asked to download it |
| **Emulator** | Its emulator starts it, full screen where possible | (Emulator games are always installed) |

The program keeps running in the background while you play, so Steam shows you as **Playing**, and the Steam
overlay and Steam Input work.

> [!IMPORTANT]
> **Close Heroic before pressing Play** on an Epic or GOG game, including from the system tray. Heroic allows only
> one copy of itself: if it's already open, that window starts the game instead of Steam's shortcut, and the
> Steam overlay and controller support don't attach. The program warns you when this happens.

### Installing an Epic game from Steam

Press **Play** on an Epic game that isn't installed. A console window opens and:

1. Shows the download size and the space it needs on disk.
2. Opens a folder window, with Heroic's default install folder already selected. Press OK, or pick another
   folder. The game goes into its own subfolder.
3. Downloads the game with Heroic's own downloader, so Heroic sees it as installed too, with a progress bar.
   **Ctrl+C** stops the download; press Play again later to resume it.
4. Offers to install what the game needs, such as Microsoft Visual C++.
5. Offers to put the game in your **Installed** collection right away. Steam closes and starts again for this
   (about 20 seconds). Then press Play to start the game.

DLC isn't downloaded this way: install DLC from Heroic.

### Installing a GOG game from Steam

Press **Play** on a GOG game that isn't installed. Heroic opens and asks whether to install it: choose **Yes**,
pick the folder in Heroic's install window and press **Install**. Heroic downloads the game (with any DLC you
choose there). Leave the console window open: when the download ends, it offers to put the game in your
**Installed** collection right away. Then close Heroic and press Play in Steam.

### Ubisoft Connect and EA app games

Play opens the game's own launcher, which starts the game or takes you to its install. After you install or
uninstall a game in Heroic, Ubisoft Connect or the EA app, run the sync to update your **Installed** collection.

## Emulator games

The program can also add the games in your folder of ROMs to Steam. Each one starts in the right emulator when you
press Play, and they all go in an **Emulator** collection. It doesn't download games, BIOS files or emulators: use
copies of games you own.

**1. Lay out your ROM folder** with a subfolder per system, the way emulator front-ends do:

```text
D:\ROMs
├─ snes\Super Mario World (USA).sfc
├─ psx\Final Fantasy VII (USA).m3u           ← plus its three .chd discs
├─ ps2\God of War (USA).iso
├─ gc\Super Mario Sunshine (USA).rvz
└─ Nintendo - Game Boy Advance\Pokemon - Emerald Version (USA, Europe).gba
```

Short names (`nes`, `snes`, `n64`, `gba`, `nds`, `3ds`, `gc`, `wii`, `wiiu`, `switch`, `psx`, `ps2`, `psp`, `ps3`,
`megadrive`, `saturn`, `dreamcast`, `xbox`...), full names (`PlayStation 2`) and No-Intro names
(`Nintendo - Game Boy Advance`) all work. Multi-disc games count once, and names are cleaned up, so
`Legend of Zelda, The - A Link to the Past (USA) (Rev 1).sfc` becomes **The Legend of Zelda: A Link to the Past**.
See [how to lay out the ROM folder](docs/user-guide.md#how-to-lay-out-the-rom-folder) for every rule.

**2. Install the emulators.** For example RetroArch with the cores you need (*Main Menu → Load Core → Download a
Core*), or standalone emulators such as Dolphin, PCSX2, DuckStation, PPSSPP, Cemu, RPCS3 or Ryujinx. The program
finds them in the usual places (including EmuDeck's, RetroBat's and LaunchBox's folders) and picks the best one for
each system. See [which emulator plays each system](docs/user-guide.md#which-emulator-plays-each-system).

**3. Turn them on in the menu.** Answer **1** to the *Emulator games* question and choose your ROM folder in the
folder window. If a system's games have no emulator, the sync says what to install and offers to let you pick the
emulator's folder.

**4. Optional: artwork.** Emulator games aren't sold on Steam, so their artwork comes from
[SteamGridDB](https://www.steamgriddb.com). Sign in there with your Steam account, copy your free API key from
<https://www.steamgriddb.com/profile/preferences/api>, and paste it when the menu asks. Without a key, only games
also sold on Steam under the same title get artwork.

Good to know:

- Emulator games are always added, even with menu option 1 ("skip games I already have on Steam").
- A game whose file you delete or move is removed from Steam at the next sync. If a whole ROM folder is missing
  (for example a disconnected drive), nothing is removed.
- Emulator settings (BIOS files, controllers, graphics) stay the emulator's own. Many systems, such as PlayStation,
  PS2 and Saturn, need BIOS files in the emulator's folder.

Full details: [Emulator games in the user guide](docs/user-guide.md#emulator-games).

## Keeping your library up to date

Run the sync again whenever something changes:

| What changed | What to do |
|---|---|
| You bought or claimed an **Epic** or **GOG** game | Open Heroic so its library refreshes, close it, then sync |
| You bought a **Ubisoft Connect** or **EA app** game | Open that launcher and wait until your library shows (for the EA app, open the Library page), then sync |
| You installed or uninstalled a game outside Steam | Sync, to update your **Installed** collection |
| You added or removed ROMs | Sync |
| You moved `SteamLibraryHub.exe` | Sync from the new place |

Every sync is a full sync that only writes what's out of date. If nothing changed, it doesn't even close Steam.

Games that disappear from a launcher's library (refunded, for example) stay in Steam unless you run the sync with
`--prune`.

### Running the sync automatically

You can run the sync on a schedule with Windows Task Scheduler. Use `--no-menu` (reuse your last answers) and
`--no-pause` (don't wait for Enter at the end). For example, every day at 4 AM:

```powershell
schtasks /Create /TN "Steam Library Hub" /SC DAILY /ST 04:00 /TR "\"$env:LOCALAPPDATA\SteamLibraryHub\SteamLibraryHub.exe\" --no-menu --no-pause"
```

> [!WARNING]
> When there are changes to write, the sync closes Steam, which ends any game you're playing on Steam. Pick a time
> when you don't play, or add `--no-restart-steam`: when Steam is open, the sync then leaves Steam's game list
> and collections alone and catches up on the next run.

## Command line

Double-clicking the program is all most people need. From a terminal you can also run:

```text
SteamLibraryHub.exe [sync] [options]    Add your games to Steam and update them (the default)
SteamLibraryHub.exe list                Show the games found in each launcher, installed or owned
SteamLibraryHub.exe remove <list>       Remove only these launchers' games, such as: remove ea
SteamLibraryHub.exe restore [options]   Remove everything the program added (see "Removing everything")
SteamLibraryHub.exe --help              Show every option
```

The options you're most likely to use:

| Option | What it does |
|---|---|
| `--dry-run` | Show what would change, without changing anything |
| `--sources <list>` | Which launchers to sync: `epic`, `gog`, `ubisoft`, `ea` or `all`, comma separated. Add `emulators` for emulator games |
| `--one-copy` / `--all-copies` | The answer to the second menu question |
| `--no-menu` | Don't ask anything; reuse the last answers |
| `--no-pause` | Don't wait for Enter at the end |
| `--no-restart-steam` | If Steam is open and changes are needed, stop instead of closing Steam |
| `--roms <folder>` | Add the emulator games in this folder (repeatable) |
| `--prune` | Remove the games that are no longer in your libraries |
| `--user <id>` | Which Steam account to sync when several use this PC (the folder name under `Steam\userdata`) |

Answers given as options are remembered, like menu answers:

```powershell
.\SteamLibraryHub.exe --sources epic,gog,ubisoft --one-copy
.\SteamLibraryHub.exe --roms "D:\ROMs" --steamgriddb-key <your key>
```

Every option, the exit codes and the advanced settings (custom Steam or Heroic folders, artwork, collections) are in
the [command reference](docs/command-reference.md).

## Updating the program

1. Download the new `.exe` from the [latest release](https://github.com/adaddariodev/steam-library-hub/releases/latest).
2. Replace the old file **in the same folder, with the same name**.

Your shortcuts keep working without a new sync, because the path stays the same. Your answers and settings are
kept. See the [changelog](CHANGELOG.md) for what's new.

### Updating from HeroicSteamSync (0.10.0 or older)

Up to version 0.10.0 the program was called `HeroicSteamSync.exe`. To switch:

1. Put `SteamLibraryHub.exe` in its permanent folder and run a sync. Your settings are carried over by themselves,
   and every game in Steam now starts with the new program. Artwork, Favorites, hidden games and your own
   collections are kept.
2. Then delete `HeroicSteamSync.exe`. If the new program isn't in the old folder `%LOCALAPPDATA%\HeroicSteamSync`,
   you can delete that folder too.

If several Steam accounts use the program on this PC, sync each of them (`--user <id>`) before deleting the old file.
If you run the sync from Windows Task Scheduler, change the task to the new file.

## Removing one launcher's games

To take only your EA games, or only your Epic games, out of Steam, start the program and choose **2**. It lists the
launchers that have games in Steam; type the number of one (or several):

```text
  1. Ubisoft Connect  24 games in Steam
  2. EA app           12 games in Steam
  3. Epic Games       180 games in Steam
```

It shows the games and asks before changing anything (Enter means no). Their collection, artwork and Steam Store
notes go with them; every other game stays, and nothing is uninstalled from your PC. The next syncs **leave that
launcher out**. To get its games back, run the sync and pick the launcher again.

From a terminal: `.\SteamLibraryHub.exe remove ea` (also `epic`, `gog`, `ubisoft` or `emulators`, comma separated; add
`--dry-run` to only look).

Full details: [Removing one launcher's games](docs/user-guide.md#removing-one-launchers-games).

## Removing everything

To take out of Steam everything the program ever added, choose **3** in the first menu, or run:

```powershell
.\SteamLibraryHub.exe restore --dry-run   # list what would be removed; change nothing
.\SteamLibraryHub.exe restore             # list it, ask, then remove it
```

It lists what it found and asks before changing anything (Enter means no).

| Removed | Kept |
|---|---|
| Every game the program added, from every launcher and every Steam account on this PC | Your Steam games |
| Its collections (Epic Games, GOG, Ubisoft, EA, Emulator, Steam) | Your own collections, such as **Installed**: only the program's games are taken out of them |
| The artwork and icons of its games | Non-Steam games you added yourself or with another tool |
| Its "Steam Store" notes | Your own notes |
| Its data folder `%LOCALAPPDATA%\SteamLibraryHub` (settings, API keys, log, backups) | `SteamLibraryHub.exe` itself, the launchers, your emulators and ROMs, and every installed game |

Before removing anything, it saves a backup of every file it changes or deletes in your **Documents** folder,
named `Steam Library Hub backup <date>.zip`, with a `How to undo.txt` inside. To get your games back, simply run
the sync again.

**To uninstall Steam Library Hub completely:** run the restore, then delete `SteamLibraryHub.exe`. Uninstall
Heroic, Ubisoft Connect or the EA app from Windows Settings if you no longer need them.

Full details: [Removing everything](docs/user-guide.md#removing-everything-steam-as-it-was).

## Privacy and what the program changes

**What it changes on your PC**

- In Steam's folder (`Steam\userdata\<your id>`): the list of non-Steam games, the collections, the library
  artwork and icons, and the Steam Store notes. Steam must be closed while the game list, collections and notes
  change, which is why the sync restarts it.
- Before each change, Steam's game list and collections file are backed up to
  `%LOCALAPPDATA%\SteamLibraryHub\backups\<date-time>\`.
- Its own files (settings, remembered lookups, the log) are in `%LOCALAPPDATA%\SteamLibraryHub`.
- Nothing runs in the background between syncs, and nothing is added to Windows' startup.

**What it sends over the internet**

It never asks for your passwords. It contacts only public services, to find each game's details:

| Service | Why |
|---|---|
| Steam Store and Steam Web API | Find each game's Steam version, artwork and icon. With your Steam Web API key, read the list of games you own on Steam |
| GOG GamesDB | Match Epic and GOG games to their Steam versions |
| EA's game catalog | Look up the titles and covers of your EA games (only the game ids are sent) |
| SteamGridDB | Artwork for emulator games, only with your API key |
| The stores' and Steam's image servers | Download covers, backgrounds, logos and icons |

Your Steam Web API key and SteamGridDB key are saved in plain text in
`%LOCALAPPDATA%\SteamLibraryHub\settings.json`, readable by your Windows account. Run the program with
`--steam-api-key ""` or `--steamgriddb-key ""` to delete them. Never share that file or the keys.

## Known limits

These come from Steam or the launchers, so no tool can change them:

- **Hours played and achievements** on your Steam profile are recorded only for games bought on Steam.
- **Steam's Downloads page** doesn't show these downloads. Epic downloads show in their console window, GOG
  downloads in Heroic, and Ubisoft and EA downloads in their own launcher.
- **Steam's built-in "Ready to play" filter** shows every non-Steam game as installed. Use your **Installed**
  collection instead.
- **Collections change only while Steam is closed**, because Steam overwrites them when it exits. That's why the
  sync, and adding a game to *Installed* right after an install, restart Steam.
- **Epic games that run through Ubisoft Connect or the EA app** also need that launcher installed.
- **GOG games installed with GOG Galaxy** count as not installed, because Heroic doesn't know them. In Heroic,
  open the game and choose **Import game** to use the copy you have.
- **Steam Store links** are found by exact title for Ubisoft Connect and EA games, so a game named differently on
  Steam gets a Steam Store search link instead.
- **Ubisoft Connect and the EA app** don't document the files the program reads. An update of theirs can stop it
  from finding your owned games until the program is updated (installed games are still found).

More: [known limits](docs/troubleshooting.md#known-limits).

## Troubleshooting

First, read `%LOCALAPPDATA%\SteamLibraryHub\last-sync.log`: it has the full output of the last sync. The most
common problems:

| Problem | What to do |
|---|---|
| Windows SmartScreen blocks the program | Choose **More info → Run anyway** (the program isn't code-signed) |
| New Epic or GOG games are missing | Open Heroic so its library refreshes, close it, then sync again |
| `Heroic's Epic library cache was not found` | Open Heroic, sign in to Epic, wait for your library, close Heroic, sync again |
| A Ubisoft Connect or EA game is missing | Open that launcher, sign in and wait until your whole library shows, then sync. With menu option 1, games you own on Steam are skipped on purpose |
| No overlay or controller in an Epic or GOG game, or Play opens Heroic's window | Heroic was already open: close it (also from the system tray) and press Play again |
| A game installed outside Steam isn't in *Installed* | Run the sync. Steam can't be changed while it's running |
| `No dynamic collection named "Installed"` | [Create it](#3-create-your-installed-collection-in-steam) and sync again |
| Games stopped starting after you moved or deleted the `.exe` | Put it back, or run the sync from its new place |
| `Several Steam users found` | Run with `--user <id>`, the folder name under `Steam\userdata` |
| An Epic copy is added although you own the game on Steam | Add a [Steam Web API key](#the-sync-menu) so the program knows your whole Steam library |
| An emulator game is missing | Put it in a folder named after its system (`snes`, `psx`, `gc`...) and check that its emulator is installed |
| You don't want one launcher's games in Steam any more | Choose **2** in the first menu: [Removing one launcher's games](#removing-one-launchers-games) |
| You want Steam back as it was | Choose **3** in the first menu, or run `SteamLibraryHub.exe restore` |

Every known problem and its fix: [troubleshooting guide](docs/troubleshooting.md).

**Still stuck?** Open a [bug report](https://github.com/adaddariodev/steam-library-hub/issues/new?template=bug_report.yml)
with your version (the first line of `SteamLibraryHub.exe --help`) and the relevant part of the log. Remove
anything personal from the log first, and never post your API keys.

## Documentation

| Guide | What's inside |
|---|---|
| [User guide](docs/user-guide.md) | Everything in detail: the menu, each launcher, emulator games, installing and playing, collections, notes, icons, removing everything |
| [Command reference](docs/command-reference.md) | Every command, option and exit code |
| [How it works](docs/how-it-works.md) | The sync step by step, what a shortcut contains, every file it changes, and how to undo one sync |
| [Troubleshooting](docs/troubleshooting.md) | Common problems and known limits |
| [Building and releasing](docs/building.md) | Building from source, tests, CI and releases |
| [Changelog](CHANGELOG.md) | What changed in each version |

## Contributing, credits and license

Bug reports, ideas and pull requests are welcome: please read [CONTRIBUTING.md](CONTRIBUTING.md) first. Report
security problems privately, as described in [SECURITY.md](SECURITY.md).

Steam Library Hub is released under the [MIT License](LICENSE). It builds on the work of these projects (see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)):

- [BoilR](https://github.com/PhilipK/BoilR) (MIT/Apache-2.0, © Philip Kristoffersen): the binary `shortcuts.vdf`
  handling, Steam path and user discovery, the clean `steam -shutdown` restart, the collections format and the
  Ubisoft Connect game discovery are ported from it.
- [Steam ROM Manager](https://github.com/SteamGridDB/steam-rom-manager): the collection `version` handling follows
  it, and the emulators' command lines follow its emulator presets.
- [Heroic Games Launcher](https://github.com/Heroic-Games-Launcher/HeroicGamesLauncher) and
  [Legendary](https://github.com/legendary-gl/legendary): the shortcut format for Epic and GOG games, the image
  conventions and the install arguments match theirs. Heroic's bundled `legendary.exe` is run as a separate
  program.
- [NSGTT](https://github.com/Phalk/nsgtt-non-steam-game-time-tracker) (file naming of notes for non-Steam games) and
  [SteamyNotes](https://github.com/pengd0t/SteamyNotes) (note layout and link markup): the Steam Store notes follow
  them.
- [GOG GamesDB](https://gamesdb.gog.com) links Epic and GOG games to their Steam versions.
- [SteamGridDB](https://www.steamgriddb.com) provides the artwork and icons of emulator games, through its public
  API.

No code from Heroic, Legendary or Steam ROM Manager is included.

> [!NOTE]
> Steam Library Hub is an independent project. It is not affiliated with, endorsed by or sponsored by Valve,
> Epic Games, GOG, Ubisoft, Electronic Arts, the Heroic Games Launcher project, SteamGridDB, any console maker or
> any emulator project. All product names, logos and trademarks belong to their owners.
