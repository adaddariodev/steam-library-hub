# sync-games-to-Steam (HeroicSteamSync)

**HeroicSteamSync** puts every game in your **Epic Games** library into your **Steam** library, whether
it is installed or not, and lets you install and play those games from Steam without the Epic Games Launcher.
It uses [Heroic Games Launcher](https://heroicgameslauncher.com) (open source, with
[Legendary](https://github.com/legendary-gl/legendary) inside) as the only Epic component on your PC.
It also adds the games installed with **Ubisoft Connect** and the **EA app**.

- **Play** on an installed Epic game in Steam starts it through Heroic.
- **Play** on a game you own but haven't installed opens a console window: you choose the folder, it downloads
  with a progress bar, installs the prerequisites, and starts the game.
- Epic games you haven't installed are kept out of your Steam **"Installed"** collection, and come back once
  installed. An **"Epic Games"** collection lists all of them.
- Every Epic game that is also sold on Steam gets a **"Steam Store" note** with the link to its Steam Store page.
- Every game gets its cover, header, hero and logo images.
- Before syncing, a short **menu** asks which launchers to sync (Ubisoft Connect, EA app, Epic, or all) and
  whether to skip games you already have on Steam or keep every copy. See [The sync menu](#the-sync-menu).
- **Apps** in your Epic library, such as Discord, are left out.

Windows only. One small `.exe`, no .NET install needed.

---

## Contents

1. [What you get, and what you don't](#what-you-get-and-what-you-dont)
2. [Setup](#setup)
3. [Running it](#running-it)
4. [The sync menu](#the-sync-menu)
5. [Ubisoft Connect and EA app](#ubisoft-connect-and-ea-app)
6. [Playing and installing from Steam](#playing-and-installing-from-steam)
7. [Installed or not: how it appears in Steam](#installed-or-not-how-it-appears-in-steam)
8. [Steam Store notes](#steam-store-notes)
9. [Command reference](#command-reference)
10. [How it works](#how-it-works)
11. [What it changes on your PC, and how to undo it](#what-it-changes-on-your-pc-and-how-to-undo-it)
12. [Troubleshooting](#troubleshooting)
13. [Known limits](#known-limits)
14. [Building and releasing](#building-and-releasing)
15. [Credits and license](#credits-and-license)

---

## What you get, and what you don't

| You get | You don't get |
|---|---|
| All your Epic games in the Steam library, with artwork | Hours and achievements on your **Steam profile**: Steam records those only for games you own on Steam |
| Install an Epic game by pressing Play in Steam | Downloads shown inside Steam's own download page: the progress is in a console window |
| Play from Steam, with "Playing" status for your friends | Steam's built-in installed filter (left panel): Steam shows every non-Steam game as installed there (your **Installed** collection is kept accurate instead, see [below](#installed-or-not-how-it-appears-in-steam)) |
| An "Epic Games" collection, and your "Installed" collection kept accurate | Ubisoft Connect or EA app games you own but haven't installed (those launchers keep that list on their servers; only installed ones are found) |
| Ubisoft Connect and EA app games installed on this PC, started through their launcher | A PC without those launchers: their games still need them to run |
| No Epic Games Launcher | A PC without Heroic: Heroic stays installed as the Epic sign-in and download engine |

---

## Setup

### 1. Install and prepare Heroic

1. Install Heroic Games Launcher for Windows from <https://heroicgameslauncher.com>.
2. Open Heroic, go to **Log in → Epic Games**, and sign in.
3. Wait until your Epic library appears in Heroic. This writes the library list the tool reads
   (`%APPDATA%\heroic\store_cache\legendary_library.json`).
4. Optional: in Heroic's **Settings → General**, set **Default installation path**. The tool offers this folder
   when you install a game from Steam (Heroic's own default is `%USERPROFILE%\Games\Heroic`).
5. **Close Heroic** (also from the system tray). See [why](#playing-and-installing-from-steam).

You don't need to install games from Heroic: the tool can do that from Steam.

### 2. Download the tool

1. Open the repository's **Releases** page and download the latest `HeroicSteamSync-<version>-win-x64.exe`.
2. Create a permanent folder, for example `%LOCALAPPDATA%\HeroicSteamSync`
   (`C:\Users\<you>\AppData\Local\HeroicSteamSync`), and put the exe there. Renaming it to
   `HeroicSteamSync.exe` is fine.

> **The folder matters.** Every Epic shortcut in Steam runs this exe from this exact path. Don't leave it in
> Downloads. If you move it later, run the sync again from the new place: the shortcuts are updated
> automatically.

Windows SmartScreen may warn the first time, because the exe is not code-signed. Choose **More info → Run anyway**.

### 3. First sync

**Double-click `HeroicSteamSync.exe`** and answer the two questions of the [menu](#the-sync-menu) by typing a
number and pressing Enter (Enter alone keeps the choice shown in brackets). If Steam is open, the tool closes it
cleanly, syncs, and starts it again. The window stays open at the end until you press Enter, so you can read what it did, and the
same output is saved to `%LOCALAPPDATA%\HeroicSteamSync\last-sync.log`.

From a terminal you can also preview first:

```powershell
.\HeroicSteamSync.exe --dry-run   # shows what would change; changes nothing
.\HeroicSteamSync.exe             # does it
```

Steam then shows all your Epic games under **Library → Collections → Epic Games**, your **Installed** collection
contains only the Epic games that are really installed, and the games sold on Steam have a **Steam Store** note
on their page.

> **Your "Installed" collection.** Steam counts every non-Steam game as installed, so a dynamic collection with the
> *installed* filter would list all your Epic games. On every sync the tool takes the not-installed ones out of it,
> exactly as if you removed them by hand (right-click → *Remove from Installed*), and puts them back once they are
> installed. It does this by default for every **dynamic** collection named `Installed` (any capitalisation).
> If you don't have one, create it in Steam (**Collections → New dynamic collection**, filter **Installed**, name
> it `Installed`) and sync again.

### 4. Updating the tool

Download the new exe from Releases and replace the old one **in the same folder, with the same name**. If the path
stays the same, the Steam shortcuts keep working without a new sync.

---

## Running it

Run the sync again when:

- you bought or claimed Epic games: **open Heroic first** so its library refreshes, close it, then sync;
- you installed or uninstalled games: the sync puts them in or takes them out of **Installed**;
- you moved the exe.

A typical run:

```text
Syncing: Ubisoft Connect, EA app, Epic Games - every copy from every launcher
Epic library (Heroic): 163 games (12 installed), 1 apps, 1 run by Ubisoft Connect / the EA app, 41 DLC ignored.
Ubisoft Connect: 1 installed games on this PC.
EA app: 0 installed games on this PC.
Steam user: 12345678   shortcuts: C:\Program Files (x86)\Steam\userdata\12345678\config\shortcuts.vdf
Shortcuts run: "C:\Users\me\AppData\Local\HeroicSteamSync\HeroicSteamSync.exe" play ...
Looking up the Steam versions of 165 games (remembered after the first time)...
  - skip Assassin's Creed Valhalla: already in Steam as "Assassins Creed: Valhalla", a shortcut to its game folder
  + add  SKULL AND BONES™  (not installed)  [Ubisoft Connect]
  + add  Hades  (not installed)
  x remove Discord (an app, not a game)
Already in Steam: 162 (to update: 0). To add: 2. To remove: 1.
Steam is open: asking it to close (steam -shutdown), it will be started again at the end...
Wrote ...\shortcuts.vdf (backup in ...\HeroicSteamSync\backups\20261211-101500).
Images: 4 written, 648 already up to date, 0 kept (changed by you in Steam), 0 failed.
"Installed": 151 not-installed Epic games kept out, 12 installed ones in.
Collections updated.
Steam Store notes: 1 written, 139 already up to date, 23 games not sold on Steam.
Starting Steam again...
Done.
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

When you start the sync by hand (double-click or a terminal), it asks two questions first:

```text
How do you want to sync your games?
  1. Agree to sync games from Ubisoft Connect
  2. Agree to sync games from EA App
  3. Agree to sync games from Epic Games Launcher
  4. Sync all
Type the number(s) of your choice, e.g. 1 3, then press Enter [4]:

Games you already have on Steam, or in more than one launcher:
  1. Sync only games I don't have on Steam (one copy of each game)
  2. Sync multiple copies from different launchers
Type 1 or 2, then press Enter [2]:
```

- **Several launchers:** type several numbers (`1 3`, `1,3` or `13`). `4` is all three.
- **Enter alone** keeps the answer in brackets: your last answer, remembered in
  `%LOCALAPPDATA%\HeroicSteamSync\settings.json`. The first time it is `4` and `2`, which is what 0.5 did.
- **A launcher you don't pick is left as it is:** its games are not added, and the shortcuts an earlier sync made
  for it are not updated or removed.
- **Epic games run by Ubisoft Connect or the EA app** (bought on Epic, such as SKULL AND BONES™) belong to choice 1
  or 2, because those launchers run them; see [below](#ubisoft-connect-and-ea-app).

### 1. Only games you don't have on Steam

- **Games you have on Steam are left out.** A game counts as "on Steam" when its Steam version (found as for the
  [Steam Store notes](#steam-store-notes)) is one of your Steam games. A shortcut that an earlier sync added for such
  a game is **removed** (with a backup, and listed as `x remove ... (you have it on Steam)`).
- **One copy of each game** across Epic, Ubisoft Connect, the EA app and the non-Steam games already in your
  library. Copies are the same game when they have the same Steam version or the same title (letters and digits
  only, so `Assassin's Creed® Valhalla` and `Assassins Creed: Valhalla` match). Which copy stays:
  1. a shortcut already in Steam that this tool didn't make (yours, BoilR's...);
  2. an installed copy;
  3. a copy the tool already synced;
  4. Epic, then Ubisoft Connect, then the EA app.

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
game by its program and name, so two shortcuts with the same name would collide. A shortcut you or another tool
made for the same installed game (pointing into its game folder, or BoilR's `uplay://` shortcut) still counts as
that copy, so it is not added twice.

### Without the menu

The menu is skipped when the input isn't a keyboard (scheduled tasks, scripts) or with `--no-menu`; the last
answers are used. The options `--sources`, `--one-copy` / `--all-copies` and `--steam-api-key` answer the questions
from the command line, and are remembered too:

```powershell
.\HeroicSteamSync.exe --sources epic,ubisoft --one-copy
.\HeroicSteamSync.exe --sources all --all-copies --no-pause
```

---

## Ubisoft Connect and EA app

| | Ubisoft Connect | EA app |
|---|---|---|
| Games found | Installed ones: `HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\<id>` with an existing `InstallDir`, named by the `Uplay Install <id>` uninstall entry (as BoilR does) | Installed ones: every game folder with `__Installer\installerdata.xml` (title and content ids), found from the uninstall entries, the EA app's download folder setting and the usual `EA Games` folders |
| The shortcut runs | `HeroicSteamSync.exe play "uplay://launch/<id>/0"` | `HeroicSteamSync.exe play "origin2://game/launch?offerIds=<content ids>&autoDownload=1"` |
| Play | Opens the link: Ubisoft Connect starts the game. The tool stays running while a program from the game's folder runs, so Steam shows you as playing | The same, with the EA app |
| Images | Steam's library images of the game's Steam version, when it is sold on Steam | The same |

**Owned but not installed** Ubisoft Connect and EA app games are not found: both launchers keep that list only on
their servers, behind your sign-in. Install the game in its launcher, then sync.

**Epic games run by Ubisoft Connect or the EA app** (Epic's catalog names a "third-party managed" launcher; in your
library: SKULL AND BONES™) keep Heroic's link like every Epic game, so they stay in the **Epic Games** collection.
Play runs Heroic's `legendary.exe launch <id> --ubisoft` (or `--origin`), which opens Ubisoft Connect (or the EA
app) signed in with your Epic account; that launcher installs the game if needed and starts it. When Ubisoft
Connect has installed the same game, it isn't added a second time from the Ubisoft Connect list.

**Apps:** Epic sells some apps (Discord, ...). Epic's catalog files them under *software* without the *games*
category (Legendary's `metadata\<id>.json`), so the sync leaves them out and removes a shortcut an earlier sync made
for them. `--include-apps` adds them anyway.

---

## Playing and installing from Steam

**Close Heroic before pressing Play in Steam.** Heroic allows only one copy of itself. If it's already open, the
game is started by that window instead of by Steam's shortcut, and the Steam overlay and Steam Input (controller)
don't attach (Heroic issue #3619). The tool warns you when this happens and still keeps Steam's "Playing" status.

### Installed game

1. Steam runs `HeroicSteamSync.exe play "heroic://launch?appName=<id>&runner=legendary"`.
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
Install into folder [D:\Games\Heroic]: 

Downloading Hades into D:\Games\Heroic. Press Ctrl+C to stop; pressing Play again resumes.

[#################-------------]   55.5%  5.48 GB    42.5 MB/s  ETA 00:01:40
Finished installation process in 245.10 seconds.

Hades is installed.

This game needs Microsoft Visual C++ 2015-2022. Install it now? Windows may ask for permission. [Y/n]:
Steam's "Installed" collection updates the next time you run the sync.

Press Enter to play now, or close this window to play later from Steam.
```

- **Folder:** press Enter for the suggested one (Heroic's default install path) or type a full path. The game goes
  into its own subfolder. The tool checks there is enough free space first.
- **Download:** done by the `legendary.exe` that ships with Heroic, with Heroic's own settings folder, so Heroic
  sees the game as installed too. It uses the same options Heroic uses: Windows build, no DLC, no
  optional-component prompt.
- **Stop and resume:** Ctrl+C stops the download. Press Play again later and it continues where it stopped.
- **Stalled downloads:** if progress doesn't move for 10 minutes (for example, the network dropped), the
  download is stopped and you can resume it with Play.
- **Prerequisites:** if the game lists any (Visual C++, DirectX, ...), the tool offers to run their installer.
  Legendary skips them when run unattended, and Heroic doesn't run them on Windows.
- **DLC:** not downloaded. Install DLC from Heroic if you need it.
- While the download runs, Steam shows you as "Playing" the game, because Steam started the tool.

---

## Installed or not: how it appears in Steam

Steam treats **every non-Steam shortcut as installed**. `shortcuts.vdf` has no field to say otherwise, so
Steam's built-in filters, such as **Ready to play** and installed-only views, always include all your Epic games.
No tool can change that from outside Steam.

What the tool does instead:

| Where | What you see |
|---|---|
| **Epic Games** collection | All your Epic games |
| Your dynamic **Installed** collection (by default) | Only the Epic games that are really installed. The others are excluded with Steam's own "remove from this collection" list; they come back automatically once installed. Games you excluded yourself that aren't Epic games stay excluded |
| Other collections of yours, with `--hide-uninstalled-in <name>` | The same, for that collection |
| Steam's built-in installed filter (left panel, *Ready to play*) | Still all Epic games: Steam has no installed flag for non-Steam games |

Installed status comes from Legendary's `installed.json` in Heroic's folder, so a game installed from Steam or
from Heroic counts as soon as it's installed. The collections are only rewritten when you run the sync: Steam
can't be edited while it's running.

Collections are written to Steam's local collections file, which Steam then syncs to your account, with a
`version` field the way Steam ROM Manager writes them. Versions 0.2–0.4 also created "Epic Games - Installed" and
"Epic Games - Not installed"; 0.5 removes them if they exist.

---

## Steam Store notes

Steam has no "store page" field for non-Steam games, so the link goes into the game's **Notes** panel (right side
of the game's page). For every Epic game that is also sold on Steam, the tool adds one note:

```text
Steam Store
Steam Store: https://store.steampowered.com/app/384190/
```

- **Finding the Steam version:** first GOG's public GamesDB, which links each Epic game to its other store
  releases (the lookup Heroic uses: `gamesdb.gog.com/platforms/epic/external_releases/<Epic id>`). If it doesn't
  know the game, the Steam Store search by title, accepted only on an exact match (case, punctuation and ™/®
  ignored). Epic exclusives simply get no note.
- **Remembered:** results are saved in `%LOCALAPPDATA%\HeroicSteamSync\steam-appids.json`, so later syncs don't look
  them up again. "Not on Steam" is checked again after 30 days; a lookup that failed because you were offline is
  tried again on the next sync.
- **Where:** Steam keeps notes as one file per game in `Steam\userdata\<id>\2371090\remote\`
  (2371090 is Steam's notes app). For a non-Steam game the file is `notes_shortcut_<name>`, with every character
  other than A–Z, a–z, 0–9 in the name replaced by `_`. The format isn't documented by Valve; this follows the
  open-source tools NSGTT (file naming) and SteamyNotes (note layout and links).
- **Your notes are safe:** the tool only adds or updates its own note (id `heroicsync-steam-store`). Notes you wrote
  in the same file are kept as they are, and a notes file it doesn't understand is left untouched.
- Turn it off with `--no-store-notes`.

---

## Command reference

```text
HeroicSteamSync [sync] [options]    add your games to Steam / update them (default)
HeroicSteamSync list   [options]    show the games of each launcher: [installed] or [ owned ]
HeroicSteamSync play <link>         what the Steam shortcuts run: heroic:// (install if needed, then play),
                                    uplay:// or origin2://
HeroicSteamSync --help
```

| Sync option | Effect |
|---|---|
| `--dry-run` | Shows what would change; writes nothing and doesn't touch Steam |
| `--no-restart-steam` | If Steam is open, stop instead (by default Steam is closed cleanly with `steam -shutdown`, synced, and started again) |
| `--no-store-notes` | Don't add the Steam Store notes |
| `--no-pause` | Don't wait for Enter at the end when started by double-click |
| `--hide-uninstalled-in <name>` | Also keep not-installed Epic games out of your collection `<name>` (repeatable). Your dynamic `Installed` collection is always handled |
| `--keep-uninstalled-in-installed` | Don't touch your `Installed` collection |
| `--collection <name>` | Name of the collection with all Epic games (default `Epic Games`) |
| `--no-collection` | Don't create or update that collection |
| `--sources <list>` | Which launchers: `epic`, `ubisoft`, `ea` or `all`, comma separated (menu choices 3, 1, 2, 4) |
| `--one-copy` | Only games you don't have on Steam, one copy of each game (menu choice 1) |
| `--all-copies` | Every copy from every launcher (menu choice 2) |
| `--steam-api-key <key>` | Check your whole Steam library for `--one-copy`; saved. `""` removes it |
| `--no-menu` | Don't ask; use the last answers |
| `--include-apps` | Also add apps from your Epic library (Discord, ...) |
| `--prune` | Remove shortcuts of Epic games no longer in your library and of Ubisoft Connect / EA app games no longer installed (picked launchers only) |
| `--no-art` | Don't download or check images |
| `--redownload-images` | Download every image again, even unchanged ones (images you replaced in Steam are still kept) |
| `--direct-heroic` | Point Epic shortcuts straight at Heroic (`Heroic.exe --no-gui heroic://...`), like Heroic's own "Add to Steam". No install from Steam and no background tracking |
| `--user <accountId>` | Which Steam user (the folder name under `Steam\userdata`). Default: the only user, or the one last signed in |
| `--steam-path <dir>` | Steam folder. Default: from the registry (`HKCU\Software\Valve\Steam\SteamPath`), else `C:\Program Files (x86)\Steam` |
| `--heroic-exe <file>` | Heroic.exe. Default: found from Windows' installed-programs list, then the usual install folders |
| `--heroic-data <dir>` | Heroic's data folder. Default: `%APPDATA%\heroic` |

---

## How it works

### Overview

```text
 Heroic (signed in to Epic)                         Steam
 ├─ store_cache\legendary_library.json  ──┐   ┌──>  userdata\<id>\config\shortcuts.vdf      (games)
 └─ legendaryConfig\legendary\            │   ├──>  userdata\<id>\config\grid\              (images)
    ├─ installed.json  ───────────────────┼───┤
    └─ user.json (Epic sign-in)           │   └──>  userdata\<id>\config\cloudstorage\
                                          │          cloud-storage-namespace-1.json         (collections)
                              HeroicSteamSync.exe sync
                                          
 Steam "Play"  ──>  HeroicSteamSync.exe play heroic://launch?appName=<id>&runner=legendary
                      ├─ installed?  yes ──> Heroic.exe --no-gui <link>  (waits until the game ends)
                      └─             no  ──> Heroic's legendary.exe install ... (console) ──> then play
```

### The sync, step by step

1. **Find Heroic and its data.** Heroic.exe comes from the installed-programs list in the registry or the usual
   folders; its data from `%APPDATA%\heroic`.
2. **Read the Epic library** from Heroic's cache, `store_cache\legendary_library.json`: app id, title, DLC flag,
   third-party store, and image links for every item.
3. **Read what's installed** from `legendaryConfig\legendary\installed.json`. Heroic's cache only changes when
   Heroic refreshes; this file changes as soon as a game is installed.
4. **Find Steam and the user.** The Steam folder comes from the registry. The user is the only folder under
   `userdata`, or the account marked `MostRecent` in `config\loginusers.vdf`.
5. **Read `shortcuts.vdf`.** This is Steam's binary KeyValues file of non-Steam games. The parser keeps every field
   and their order, so entries the tool doesn't change are written back byte-for-byte. Unknown value types stop
   the sync rather than risk damaging the file.
6. **Plan:**
   - take only the launchers picked in the menu;
   - skip DLC (they're installed with their game) and apps (Epic's *software* category, e.g. Discord);
   - skip games already in Steam through the Epic launcher or Ubisoft Connect (for example added by BoilR), or
     through a shortcut that points into the game's folder;
   - with "only games I don't have on Steam": skip games you have on Steam and keep one copy of each game
     ([details](#1-only-games-you-dont-have-on-steam));
   - recognise games already added by this tool or by Heroic's "Add to Steam", so nothing is added twice;
   - games already in Steam are compared with what a first sync would write: name (Epic's current title),
     program, folder, launch options, overlay and controller switches, and the id that follows from them.
     Anything different is updated; the hidden flag, last-played time and any other field stay as they are.
7. **If Steam is running** and something must be written: run
   `steam.exe -shutdown` and wait up to 30 seconds. Steam is never killed. Steam rewrites `shortcuts.vdf` when it
   exits, so writing while it runs would be lost.
8. **Write `shortcuts.vdf`:** backup first, then write to a temporary file and swap it in, so the file is never
   half-written.
9. **Images:** for every synced shortcut, download the images it doesn't have yet into `config\grid`
   (Ubisoft Connect and EA app games: Steam's own library images of their Steam version):

   | File | Steam uses it for | Source (Epic image from Heroic's cache) |
   |---|---|---|
   | `<id>p.jpg/png` | Portrait cover in the library grid | tall box art |
   | `<id>.jpg/png` | Wide header | wide box art |
   | `<id>_hero.jpg/png` | Banner on the game's page | wide box art |
   | `<id>_logo.png` | Logo over the banner | Epic logo, or a transparent 1×1 image that hides the title text |

   Every image is checked on every sync. The tool records what it wrote in each slot (a SHA-256 hash and the
   source address, in `%LOCALAPPDATA%\HeroicSteamSync\artwork-<user>.json`):
   - missing image → downloaded;
   - image the tool wrote, source unchanged → left as is (no download);
   - image the tool wrote, Epic's image changed → downloaded again;
   - image that no longer matches what the tool wrote → you replaced it in Steam → kept;
   - image from before 0.4 (no record yet) → downloaded again once and recorded, as on a first sync.

   When a shortcut's id changes, its images and their records are renamed to the new id.
10. **Collections:** in `cloudstorage\cloud-storage-namespace-1.json`, create or update the "Epic Games" collection, and
    update the exclusion list (`removed`) of your dynamic `Installed` collection (and any `--hide-uninstalled-in`
    ones): not-installed Epic games in, installed Epic games out. For your collections only the game lists,
    timestamp and version change. Only changed entries are rewritten; all
    other entries stay byte-for-byte. Unchanged collections aren't rewritten, so a sync with nothing new
    doesn't need to close Steam.
11. **Steam Store notes:** look up the Steam app of every Epic game (see [Steam Store notes](#steam-store-notes)) and
    add or update the "Steam Store" note in its notes file.
12. **Start Steam** again if it was closed by the tool.

### What a shortcut contains

```text
AppName        Hades
Exe            "C:\Users\me\AppData\Local\HeroicSteamSync\HeroicSteamSync.exe"
StartDir       "C:\Users\me\AppData\Local\HeroicSteamSync"
LaunchOptions  play "heroic://launch?appName=Min&runner=legendary"
```

- The game's install folder is **not** in the shortcut, so the same shortcut works before and after installing.
- The `heroic://` link is kept in the launch options, so Heroic recognises the shortcut as its own and its
  "Add to Steam" never creates a duplicate.
- Steam identifies a shortcut by `crc32(Exe + AppName) | 0x80000000`, the scheme used by Steam ROM Manager, BoilR
  and Heroic. The same number names the images and is listed in collections. Changing the exe path changes the
  id, which is why the tool renames images when that happens.

### How an install is checked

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

### Source layout

| File | Role |
|---|---|
| `Program.cs` | Command line: `sync`, `list`, `play`, options |
| `Menu.cs` | The sync menu and `settings.json` |
| `Library/LibraryGame.cs` | One game from any launcher; recognises the tool's own shortcuts |
| `Library/EpicLibrary.cs` | Heroic library → games (apps, Ubisoft/EA-run Epic games) |
| `Library/UbisoftLibrary.cs`, `Library/EaLibrary.cs` | Installed Ubisoft Connect and EA app games |
| `Steam/SteamOwnership.cs` | Which Steam games you have (local files or the Steam Web API) |
| `Sync.cs` | Plans and applies the sync; backups, atomic writes, Steam stop/start, image renames |
| `Launcher.cs` | `play`: launch through Heroic and wait; console install with progress, checks, prerequisites |
| `ShortcutTarget.cs` | What shortcuts point to (this exe, `dotnet` + dll, or Heroic directly) |
| `Heroic/HeroicInstall.cs` | Finds Heroic; reads the library cache, `installed.json`, default install path; Heroic's link format |
| `Steam/SteamInstall.cs` | Finds Steam and the user; clean shutdown and start |
| `Steam/ShortcutsFile.cs`, `Vdf/BinaryVdf.cs` | Binary `shortcuts.vdf` read/write that keeps everything it doesn't change |
| `Steam/ShortcutIds.cs` | CRC-32 and Steam's shortcut id scheme |
| `Steam/Collections.cs` | Edits Steam's collections file |
| `Artwork.cs` | Image download into `grid` |
| `SteamStore.cs` | Steam app lookup (GOG GamesDB, Steam Store search) and the Steam notes files |
| `ConsoleLog.cs` | `last-sync.log`, and the "Press Enter to close" when started by double-click |

---

## What it changes on your PC, and how to undo it

| File | When | Backup |
|---|---|---|
| `Steam\userdata\<id>\config\shortcuts.vdf` | Sync, when games are added, updated or removed | Yes |
| `Steam\userdata\<id>\config\cloudstorage\cloud-storage-namespace-1.json` | Sync, when a collection changes | Yes |
| `Steam\userdata\<id>\config\grid\<id>*.png/jpg` | Sync: images written or refreshed; renamed when an id changes | No. Images you replaced in Steam are never overwritten |
| `%LOCALAPPDATA%\HeroicSteamSync\artwork-<id>.json` | Sync: which image the tool wrote in each slot | n/a |
| `Steam\userdata\<id>\2371090\remote\notes_shortcut_<name>` | Sync: the Steam Store note is added or updated | No. Only the tool's own note changes; your notes in the file stay |
| `%LOCALAPPDATA%\HeroicSteamSync\steam-appids.json` | Sync: which Steam app each Epic game is | n/a |
| `%LOCALAPPDATA%\HeroicSteamSync\last-sync.log` | Every sync: its output | n/a |
| `%LOCALAPPDATA%\HeroicSteamSync\settings.json` | Sync: your menu answers and Steam Web API key | n/a |
| `%APPDATA%\heroic\legendaryConfig\legendary\...` | Installing a game from Steam (through Heroic's legendary.exe) | n/a, this is Heroic's normal data |
| Your chosen install folder | Installing a game from Steam | n/a |

Backups go to `%LOCALAPPDATA%\HeroicSteamSync\backups\<date-time>\`.

**Undo a sync:** close Steam, copy `shortcuts.vdf` (and `cloud-storage-namespace-1.json`) from the backup folder
back into `Steam\userdata\<id>\config\` (and its `cloudstorage` subfolder), start Steam.
**Remove the Epic games from Steam:** do the same with the backup from before your first sync, or remove the
shortcuts in Steam (right-click → Manage → Remove non-Steam game from your library).
**Uninstall a game:** use Heroic. Then run the sync so it leaves *Installed*.

---

## Troubleshooting

| Problem | What to do |
|---|---|
| `Heroic's Epic library cache was not found` | Open Heroic, sign in to Epic, wait for the library, close Heroic, sync again |
| `Heroic.exe not found` | Pass `--heroic-exe "C:\Program Files\Heroic\Heroic.exe"` (your path) |
| `Steam is running...` (exit code 2) | Close Steam, or run without `--no-restart-steam` |
| Nothing seems to change | Read `%LOCALAPPDATA%\HeroicSteamSync\last-sync.log`: it has the output of the last sync |
| A game sold on Steam has no Steam Store note | Check the log line `Steam Store notes:`. If the game is counted as "not sold on Steam", its Epic title may differ from the Steam one |
| `Several Steam users found` | Add `--user <folder name under Steam\userdata>` |
| New Epic games are missing | Open Heroic so its library refreshes, close it, sync again |
| A game installed from Steam is missing from *Installed* | Run the sync (Steam can't be edited while it runs) |
| `No dynamic collection named "Installed"` | Create it in Steam: Collections → New dynamic collection, filter Installed, name `Installed`; sync again |
| Play opens Heroic's window, or no overlay/controller in game | Heroic was already open: close it (also from the tray) and press Play again |
| `You are not signed in to Epic in Heroic` | Sign in again in Heroic (Epic sessions expire), close it, press Play |
| `Installation did not finish: ...` | Read the reason; press Play to resume. If it keeps failing, install from Heroic |
| Shortcuts stopped working after moving or deleting the exe | Put the exe back, or run the sync from its new location |
| A collection is empty after a sync | Check the log, then open an issue |
| SmartScreen blocks the exe | More info → Run anyway (the exe isn't code-signed) |
| An Epic copy is added although you own the game on Steam | Without a Steam Web API key only the Steam games installed or played on this PC are known; add a key ([how](#1-only-games-you-dont-have-on-steam)) |
| A Ubisoft Connect or EA app game is missing | Only installed games are found. Check it's installed in that launcher, then sync |
| Play on a Ubisoft Connect / EA app game does nothing | Make sure that launcher is installed and you're signed in to it |
| `--one-copy` removed a shortcut you wanted | Run with `--all-copies` (or answer 2), or restore it from the backup |

---

## Known limits

- **Windows only.**
- **Steam's built-in "installed" state can't be changed** for non-Steam games; your `Installed` collection and the
  Epic collections are kept accurate instead.
- **No Steam hours or achievements** for Epic games on your Steam profile.
- **Heroic must be closed** when you press Play, for overlay and controller support.
- **Installing from Steam skips DLC** and optional components; use Heroic for those.
- **Ubisoft Connect and EA app:** only installed games are found, and they still need their launcher to run.
  EA app launching (`origin2://` with the content ids from `installerdata.xml`) follows EA's own instructions but
  was not tested on a PC with EA games.
- **"Games you have on Steam"** without a Steam Web API key covers only the games installed or played on this PC.
- **Same game, different titles:** copies are matched by Steam version or exact title (letters and digits); a game
  sold under different names and not on Steam may be kept twice.
- **Epic sign-in, updates and cloud saves** are Heroic's: when a game starts, Heroic's settings decide.
- Steam's collections file format and the `heroic://` link are not documented by Valve or Heroic; a future
  Steam or Heroic update could require changes here.
- Tested against real Steam files and a simulated Legendary; real downloads depend on Epic and Legendary
  behaving as in Legendary 0.21.x (the version Heroic ships at the time of writing).

---

## Building and releasing

### Build

```powershell
# Windows, .NET 8 SDK
dotnet publish src\HeroicSteamSync -c Release -r win-x64
# -> src\HeroicSteamSync\bin\Release\net8.0\win-x64\publish\HeroicSteamSync.exe  (single file, self-contained, trimmed)

# tests (no NuGet packages needed)
dotnet run --project tests\HeroicSteamSync.Tests
```

The tests cover the binary VDF reader/writer (byte-for-byte round trips on real files), shortcut ids, planning,
collections (including Steam's real format and the user's own dynamic collections), image renames, and an
end-to-end sync on a fake Steam and Heroic folder. The test fixtures are real Steam files from the author's PC:
keep the repository private or replace them before publishing it.

### Releases (GitHub Actions)

`.github/workflows/release.yml` runs on every push to `main`, on Windows:

1. reads `<Version>` from `src/HeroicSteamSync/HeroicSteamSync.csproj`;
2. runs the tests;
3. publishes the single-file exe and checks that it starts (`--help`);
   then runs it for real on Windows against a fake Steam + Heroic folder: the shortcut, the collection and the
   Steam Store note (live GamesDB lookup for ABZU) must be written, and a second run must find nothing to change;
4. **only if there is no `v<Version>` tag yet:** creates a GitHub Release `v<Version>` with
   `HeroicSteamSync-<Version>-win-x64.exe` and auto-generated notes;
5. then deletes all but the **2 newest releases**, with their tags.

Builds are not stored as Actions artifacts, so they don't use the account's Actions storage.

**To release:** change `<Version>` (e.g. `0.2.1` → `0.2.2`) and push to `main`.

---

## Credits and license

MIT License, see `LICENSE`.

- [BoilR](https://github.com/PhilipK/BoilR) (MIT/Apache-2.0, © Philip Kristoffersen): the binary `shortcuts.vdf`
  handling, Steam path and user discovery, the clean `steam -shutdown` restart, the collections format and the
  Ubisoft Connect game discovery are ported from it. See `THIRD-PARTY-NOTICES.md`.
- [Steam ROM Manager](https://github.com/SteamGridDB/steam-rom-manager): the collection `version` handling follows it.
- [NSGTT](https://github.com/Phalk/nsgtt-non-steam-game-time-tracker) (file naming of notes for non-Steam games) and
  [SteamyNotes](https://github.com/pengd0t/SteamyNotes) (note layout and link markup): the Steam Store notes follow them.
- [GOG GamesDB](https://gamesdb.gog.com) links Epic games to their Steam versions.
- [Heroic Games Launcher](https://github.com/Heroic-Games-Launcher/HeroicGamesLauncher) and
  [Legendary](https://github.com/legendary-gl/legendary): the shortcut format, image conventions and install
  arguments match theirs. No code from Heroic, Legendary or Steam ROM Manager is included; Heroic's bundled
  `legendary.exe` is run as a separate program.

Not affiliated with Valve, Epic Games or the Heroic project.
