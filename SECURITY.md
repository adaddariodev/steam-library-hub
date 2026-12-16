# Security policy

## Supported versions

Only the [latest release](https://github.com/adaddariodev/sync-games-to-Steam/releases/latest) receives fixes.

## Reporting a vulnerability

Please **don't open a public issue** for a security problem. Instead, report it privately through
[GitHub's private vulnerability reporting](https://github.com/adaddariodev/sync-games-to-Steam/security/advisories/new).

Include what you found, how to reproduce it, and the version you tested. You'll get an answer as soon as
possible, and you'll be credited in the fix unless you prefer otherwise.

## What HeroicSteamSync stores

- `%LOCALAPPDATA%\HeroicSteamSync\settings.json` holds your menu answers and, if you gave one, your **Steam Web API
  key in plain text**, readable by your Windows account. Remove it with `--steam-api-key ""`.
- Your Epic sign-in stays in Heroic's own folder; HeroicSteamSync never reads or stores your Epic credentials.
- The release exe is not code-signed. Download it only from this repository's Releases page.
