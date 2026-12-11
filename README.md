# sync-games-to-Steam (HeroicSteamSync)

Puts **every game in your Epic library** into your Steam library — installed or not — using
[Heroic Games Launcher](https://heroicgameslauncher.com) instead of the Epic Games Launcher.

- **Installed game:** Play in Steam starts it through Heroic. The tool stays in the background while you play,
  so Steam shows you as playing.
- **Not installed:** Play in Steam opens a console window that asks for the install folder (default: Heroic's),
  checks free space, downloads the game with a progress bar, offers to install its prerequisites (VC++ etc.),
  then starts it. The download uses the `legendary.exe` that comes with Heroic and Heroic's own settings, so
  Heroic sees the game as installed too. Ctrl+C stops; pressing Play again resumes.
- **Installed or not, at a glance:** Steam treats every non-Steam shortcut as installed and has no setting to
  change that. The sync therefore keeps three collections up to date: **Epic Games**,
  **Epic Games - Installed** and **Epic Games - Not installed**. With `--hide-uninstalled-in Installed` it also
  keeps uninstalled Epic games out of your own dynamic "Installed" collection.
- Each game gets library images (cover, header, hero, logo).

## Requirements

- Windows, Steam, and **Heroic** installed and signed in to your Epic account.
- Open Heroic once so its library loads; the tool reads `%APPDATA%\heroic\store_cache\legendary_library.json`
  and, for what is installed, `%APPDATA%\heroic\legendaryConfig\legendary\installed.json`.

## Build

```powershell
# on Windows with the .NET 8 SDK (needs NuGet for the Windows runtime pack)
dotnet publish src\HeroicSteamSync -c Release -r win-x64
# -> src\HeroicSteamSync\bin\Release\net8.0\win-x64\publish\HeroicSteamSync.exe  (single file, no .NET install needed)
```

Or use the portable build with an installed .NET 8 runtime: `dotnet HeroicSteamSync.dll ...`
(the shortcuts then run `dotnet.exe` with the dll).

Tests: `dotnet run --project tests\HeroicSteamSync.Tests`

### Releases

`.github/workflows/release.yml` builds and tests every push to `main` on Windows. When `<Version>` in
`src/HeroicSteamSync/HeroicSteamSync.csproj` has no `v<Version>` tag yet, it also creates a GitHub Release with
`HeroicSteamSync-<Version>-win-x64.exe` and auto-generated notes, then deletes all but the 2 newest releases (with
their tags). To release: bump `<Version>` and push to `main`. Builds are not kept as Actions artifacts, so they
don't use the account's Actions storage.

## Use

Put the program in a permanent folder first (e.g. `%LOCALAPPDATA%\HeroicSteamSync`): every Steam shortcut runs it.

```powershell
HeroicSteamSync list                                   # your Epic games: installed / owned
HeroicSteamSync --dry-run                              # what would change in Steam; writes nothing
HeroicSteamSync --restart-steam                        # close Steam cleanly, sync, start Steam again
HeroicSteamSync --restart-steam --hide-uninstalled-in Installed
```

Run the sync again after buying or claiming games (open Heroic first so its library refreshes), and after
installing games, to move them to "Epic Games - Installed". Steam can't be changed while it runs, so a game
installed from Steam moves collections at the next sync.

| Option | Meaning |
|---|---|
| `--hide-uninstalled-in <name>` | Keep not-installed Epic games out of one of your collections (yours stay as they are) |
| `--collection <name>` / `--no-collection` | Base name of the three collections, or none |
| `--include-third-party` | Also add Epic games that need the EA app or Ubisoft Connect (skipped by default) |
| `--prune` | Remove Epic shortcuts for games no longer in your library |
| `--direct-heroic` | Point shortcuts straight at Heroic, as Heroic's own "Add to Steam" does (no install from Steam) |
| `--no-art` | Don't download images |
| `--user <id>` / `--steam-path <dir>` / `--heroic-exe <file>` / `--heroic-data <dir>` | Override what is found automatically |

## Rules worth knowing

- **Close Heroic before pressing Play in Steam.** If Heroic is already open, it starts the game itself, so the
  Steam overlay and controller support don't attach (Heroic issue #3619). The tool still waits for the game's
  processes, so Steam keeps showing you as playing.
- While a game downloads after you pressed Play, Steam shows you as playing.
- Changing where shortcuts point (first run of 0.2, moving the program, `--direct-heroic`) changes their Steam ids;
  images are moved along, but Steam's "last played" for those shortcuts starts over.
- Before every write, `shortcuts.vdf` and the collections file are copied to
  `%LOCALAPPDATA%\HeroicSteamSync\backups\<date-time>\`. To undo: close Steam and copy them back.
- Other Steam shortcuts and collections are kept byte-for-byte; images you set in Steam are never replaced.
- Hours and achievements do not appear on your Steam profile; Steam records those only for games owned on Steam.

## How it works

1. Reads Heroic's Epic library cache and Legendary's `installed.json`; skips DLC, and EA/Ubisoft-managed titles
   unless asked.
2. Reads `Steam\userdata\<user>\config\shortcuts.vdf` (binary KeyValues) and finds games already added — by
   this tool, by Heroic's own "Add to Steam", or by BoilR/Epic launcher shortcuts — so nothing is duplicated.
3. Shortcuts run `HeroicSteamSync.exe play "heroic://launch?appName=<id>&runner=legendary"`. The heroic:// link is
   kept so Heroic recognises the shortcut as its own and never adds a second one.
4. Shortcut id = `crc32(Exe + AppName) | 0x80000000`; images go to `config\grid\<id>p`, `<id>`, `<id>_hero`, `<id>_logo`.
5. Collections live in `config\cloudstorage\cloud-storage-namespace-1.json`. Changed entries get
   `version` = timestamp, as Steam ROM Manager writes them; without it Steam kept the collection but emptied it.
6. `play` checks `installed.json`. If the game is missing it runs Heroic's legendary.exe
   (`install <id> -y --platform Windows --base-path <dir> --skip-dlcs --skip-sdl`, the same arguments Heroic uses)
   with `LEGENDARY_CONFIG_PATH` set to Heroic's folder, and only reports success when the exit code, legendary's
   own "Finished installation" line, the absence of a leftover resume file and `installed.json` all agree,
   because legendary exits with 0 on many failures.

## Credits

Ported from [BoilR](https://github.com/PhilipK/BoilR) (MIT/Apache-2.0, © Philip Kristoffersen): binary
shortcuts.vdf handling, Steam path and user discovery, the clean `steam -shutdown` restart, and the collections
format. The collection `version` handling follows [Steam ROM Manager](https://github.com/SteamGridDB/steam-rom-manager).
Shortcut and image conventions match Heroic's `nonesteamgame` module; no Heroic or Steam ROM Manager code is
included. See `THIRD-PARTY-NOTICES.md`.
