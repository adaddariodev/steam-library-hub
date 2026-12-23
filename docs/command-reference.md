# Command reference

[← Back to the README](../README.md)

```text
SteamLibraryHub [sync] [options]    add your games to Steam / update them (default)
SteamLibraryHub list   [options]    show the games of each launcher: [installed] or [ owned ]
SteamLibraryHub remove <list>       remove only these launchers' games from Steam, and leave them out of the next syncs:
                                    epic, gog, ubisoft, ea or emulators, comma separated
SteamLibraryHub restore [options]   remove everything this tool added to Steam and this PC (Steam as it was)
SteamLibraryHub play <link>         what the Steam shortcuts run: heroic:// (Epic: install if needed, then play;
                                    GOG: Heroic installs it if needed), uplay://, origin2:// or emulator://
                                    (start the game in its emulator)
SteamLibraryHub --help
```

| Sync option | Effect |
|---|---|
| `--dry-run` | Shows what would change; writes nothing and doesn't touch Steam |
| `--no-restart-steam` | If Steam is open, stop instead (by default Steam is closed cleanly with `steam -shutdown`, synced, and started again) |
| `--no-store-notes` | Don't add the Steam Store notes |
| `--no-steam-collection` | Don't create or update the "Steam" collection (only the games of your Steam account) |
| `--no-icons` | Don't set the games' Steam icons in the library list |
| `--no-pause` | Don't wait for Enter at the end when started by double-click |
| `--hide-uninstalled-in <name>` | Also keep not-installed games out of your collection `<name>` (repeatable). Your dynamic `Installed` collection is always handled |
| `--keep-uninstalled-in-installed` | Don't touch your `Installed` collection |
| `--collection <name>` | Name of the collection with all Epic games (default `Epic Games`) |
| `--no-collection` | Don't create or update the "Epic Games", "GOG", "Ubisoft", "EA" and "Emulator" collections |
| `--sources <list>` | Which launchers: `epic`, `gog`, `ubisoft`, `ea` or `all`, comma separated (menu choices 3, 4, 1, 2, 5). Add `emulators` to also add [emulator games](user-guide.md#emulator-games) from your saved ROM folders; `--sources emulators` alone keeps the launchers you picked last time |
| `--one-copy` | Only games you don't have on Steam, one copy of each game (menu choice 1) |
| `--all-copies` | Every copy from every launcher (menu choice 2) |
| `--steam-api-key <key>` | Check your whole Steam library for `--one-copy`; saved. `""` removes it |
| `--no-menu` | Don't ask; use the last answers |
| `--include-apps` | Also add apps from your Epic library (Discord, ...) |
| `--prune` | Remove shortcuts of games no longer in your libraries (picked launchers only; nothing is removed for a launcher whose library can't be read) |
| `--no-art` | Don't download or check images |
| `--redownload-images` | Download every image again, even unchanged ones (images you replaced in Steam are still kept) |
| `--direct-heroic` | Point Epic and GOG shortcuts straight at Heroic (`Heroic.exe --no-gui heroic://...`), like Heroic's own "Add to Steam". No install from Steam and no background tracking |
| `--user <accountId>` | Which Steam user (the folder name under `Steam\userdata`). Default: the only user, or the one last signed in |
| `--steam-path <dir>` | Steam folder. Default: from the registry (`HKCU\Software\Valve\Steam\SteamPath`), else `C:\Program Files (x86)\Steam` |
| `--heroic-exe <file>` | Heroic.exe. Default: found from Windows' installed-programs list, then the usual install folders |
| `--heroic-data <dir>` | Heroic's data folder. Default: `%APPDATA%\heroic` |

| Emulator games option | Effect |
|---|---|
| `--roms <folder>` | Add the [emulator games](user-guide.md#emulator-games) in this folder of ROMs, with a folder per system (repeatable; the folders given replace the saved ones). Turns emulator games on; saved |
| `--no-emulators` | Don't add emulator games. The ones already in Steam stay |
| `--emulators-folder <folder>` | Also look for emulators in this folder and 4 levels of subfolders, before the usual places (repeatable; added to the saved ones) |
| `--steamgriddb-key <key>` | Your SteamGridDB API key (<https://www.steamgriddb.com/profile/preferences/api>), for the emulator games' covers, banners, logos and icons; saved. `""` removes it |

`list` also shows your emulator games, with their system (`[SNES]`, `[PS2]`...), once a ROM folder is saved.
`--no-art` also skips the SteamGridDB lookup.

| Remove and restore option | Effect |
|---|---|
| `--dry-run` | Shows what would be removed; changes nothing |
| `--yes` | Don't ask before removing. Needed when nobody can answer (a script, redirected input); without it nothing is changed |
| `--no-backup` | Don't keep the zip of everything changed or deleted (by default it goes to your Documents folder, or for `remove` to `%LOCALAPPDATA%\SteamLibraryHub\backups`) |
| `--no-restart-steam` | If Steam is open, stop instead of closing it cleanly and starting it again |
| `--user <accountId>` | Change only this Steam user. Default: every Steam user on this PC |
| `--steam-path <dir>` | Steam folder, as for the sync |

They are also choices **2** and **3** of the first menu. What they remove and keep:
[one launcher's games](user-guide.md#removing-one-launchers-games),
[everything](user-guide.md#removing-everything-steam-as-it-was). Without a list, `remove` asks which launchers. Exit codes: `0` done (or nothing to remove, or
you answered no) · `1` not done (no `--yes` without a console, a file that couldn't be written or removed) ·
`2` Steam is open and `--no-restart-steam` was given · `3` Steam didn't close within 60 seconds.
