# Test fixtures

Files in Steam's exact on-disk format, used by the tests to check byte-for-byte round trips and real-world
parsing. Their content is anonymized: they contain no personal data.

| File | What it is |
|---|---|
| `shortcuts.vdf` | A `shortcuts.vdf` written by Steam, with one hand-made non-Steam shortcut (Assassin's Creed Valhalla, pointing into its game folder) |
| `shortcuts_synced.vdf` | The same file after Heroic's "Add to Steam": the Valhalla shortcut plus 24 Heroic shortcuts (`Example Game 01`–`24`, made-up Epic ids) |
| `collections.json` | Steam's `cloud-storage-namespace-1.json`, with static and dynamic collections (including a dynamic `Installed` one), deleted entries and other Steam keys |
| `collections_synced.json` | The same file after an older sync, where Steam emptied the `Epic Games` collection |

The anonymized files keep every field, its type and its order as Steam writes them; only names, Steam app ids,
Epic ids and game lists were replaced.

**Never add a file straight from your own PC.** Steam files contain your account id, your library and your
collection names. Anonymize them first, and keep the tests passing with the anonymized copy.
