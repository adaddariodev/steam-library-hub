# Contributing to Steam Library Hub

Thanks for your interest in improving Steam Library Hub (SLH)! Bug reports, ideas, documentation fixes and pull requests
are all welcome.

## Reporting a bug

Open a [bug report](https://github.com/adaddariodev/steam-library-hub/issues/new?template=bug_report.yml) and
include:

- the Steam Library Hub version (the first line of `SteamLibraryHub.exe --help`);
- what you did, what you expected and what happened;
- the relevant part of `%LOCALAPPDATA%\SteamLibraryHub\last-sync.log`.

> [!IMPORTANT]
> Logs and Steam files can contain your Windows user name, your Steam account id and your game library.
> Remove anything you don't want to share before posting. Never post your Steam Web API key
> (it is stored in `settings.json`).

For a security problem, don't open a public issue: follow [SECURITY.md](SECURITY.md).

## Suggesting a feature

Open a [feature request](https://github.com/adaddariodev/steam-library-hub/issues/new?template=feature_request.yml)
describing the problem you want solved. For a larger change, please open an issue to discuss it before writing the
code, so we can agree on the approach.

## Development setup

1. Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
2. Clone the repository and build:

   ```powershell
   git clone https://github.com/adaddariodev/steam-library-hub.git
   cd steam-library-hub
   dotnet build
   ```

3. Run the tests (no NuGet packages needed):

   ```powershell
   dotnet run --project tests/SteamLibraryHub.Tests
   ```

The tool targets Windows, but the code and the tests build and run on Linux and macOS too. See
[docs/building.md](docs/building.md) for publishing the exe, and [docs/how-it-works.md](docs/how-it-works.md#source-layout)
for a map of the source.

Before trying a change on your own Steam library, use `--dry-run`, and keep the backups in
`%LOCALAPPDATA%\SteamLibraryHub\backups`.

## Pull requests

- Branch from `main` and keep each pull request focused on one change.
- Add or update tests in `tests/SteamLibraryHub.Tests/Program.cs` for any behaviour you change.
- Make sure `dotnet build` has no warnings and every test passes.
- Update the documentation (`README.md` or `docs/`) when behaviour or options change, and add a line to the
  `[Unreleased]` section of [CHANGELOG.md](CHANGELOG.md).
- Follow the existing code style; [`.editorconfig`](.editorconfig) has the basics.
- Never commit real files from your own PC (Steam's `shortcuts.vdf`, collections, logs). Test fixtures must be
  anonymized, see [the fixtures README](tests/SteamLibraryHub.Tests/Fixtures/README.md).

### Guiding principles

- **Never damage the user's Steam data.** Back up before writing, write atomically, refuse to write files the
  tool doesn't fully understand, and never kill Steam.
- **Keep the user's own choices.** Hidden games, custom artwork, their notes and their collections stay as they are.
- **Re-running is safe.** A second sync with nothing new must change nothing.
- **Everything can be undone.** The `restore` command removes what the tool added by recognising it; a new launcher
  or feature must follow [its rules](docs/how-it-works.md#what-the-restore-counts-as-the-tools) or extend it.

## Releases

Maintainers release by bumping `<Version>` in `src/SteamLibraryHub/SteamLibraryHub.csproj` and merging to `main`;
GitHub Actions builds and publishes the release. See [docs/building.md](docs/building.md#releases).

## License

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
