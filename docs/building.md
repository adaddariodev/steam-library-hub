# Building and releasing

[← Back to the README](../README.md)

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows to publish the release `.exe`. The library code and the tests also build and run on Linux and macOS,
  which is handy for development.

## Build

```powershell
# Debug build
dotnet build

# Release: single file, self-contained, trimmed
dotnet publish src\SteamLibraryHub -c Release -r win-x64
# -> src\SteamLibraryHub\bin\Release\net8.0\win-x64\publish\SteamLibraryHub.exe
```

## Tests

The test project is a small, dependency-free runner (no NuGet packages needed):

```powershell
dotnet run --project tests\SteamLibraryHub.Tests
```

The tests cover the binary VDF reader and writer (byte-for-byte round trips on files written by Steam), shortcut
ids, planning, collections (Steam's real format, including the user's own dynamic collections), image handling,
the sync menu, Ubisoft Connect and EA app discovery, and end-to-end syncs on a fake Steam and Heroic folder.

The files in [`tests/SteamLibraryHub.Tests/Fixtures`](../tests/SteamLibraryHub.Tests/Fixtures) keep Steam's exact
on-disk format, with anonymized content: see the [fixtures README](../tests/SteamLibraryHub.Tests/Fixtures/README.md).

## Continuous integration

| Workflow | Runs on | What it does |
|---|---|---|
| [`ci.yml`](../.github/workflows/ci.yml) | Pull requests | Builds and runs the tests on Windows and Linux |
| [`release.yml`](../.github/workflows/release.yml) | Pushes to `main` | Tests, publishes, smoke-tests the exe and, for a new version, creates a GitHub Release |

## Releases

`release.yml` runs on every push to `main`, on Windows:

1. reads `<Version>` from `src/SteamLibraryHub/SteamLibraryHub.csproj`;
2. runs the tests;
3. publishes the single-file exe and checks that it starts (`--help`),
   then runs it for real against a fake Steam and Heroic folder: the shortcut, the collection and the
   Steam Store note (live GamesDB lookup for ABZU) must be written, a second run must find nothing to change, and
   a third run with a ROM folder and a fake RetroArch must add the emulator game and its "Emulator" collection;
4. **only if there is no `v<Version>` tag yet:** creates a GitHub Release `v<Version>` with
   `SteamLibraryHub-<Version>-win-x64.exe` and auto-generated notes;
5. then deletes every older release with its tag, so only the **newest release** is left.

Builds are not stored as Actions artifacts, so they don't use the account's Actions storage.

**To release:** add the changes to [`CHANGELOG.md`](../CHANGELOG.md), change `<Version>` in the csproj
(e.g. `0.6.0` → `0.6.1`) and merge to `main`. `<Version>` is the only place the version number lives.
