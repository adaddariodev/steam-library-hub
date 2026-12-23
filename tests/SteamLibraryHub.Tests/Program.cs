using System.Text;
using System.Text.Json;
using SteamLibraryHub;
using SteamLibraryHub.Emulation;
using SteamLibraryHub.Heroic;
using SteamLibraryHub.Library;
using SteamLibraryHub.Steam;
using SteamLibraryHub.Vdf;

// Minimal test runner: no NuGet packages needed.
var tests = new List<(string Name, Func<Task> Body)>();
void Test(string name, Action body) => tests.Add((name, () => { body(); return Task.CompletedTask; }));
void TestAsync(string name, Func<Task> body) => tests.Add((name, body));
void Eq<T>(T expected, T actual, string what = "")
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"{what} expected <{expected}> but got <{actual}>");
}
void True(bool cond, string what) { if (!cond) throw new Exception(what); }

string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
const string HeroicExe = @"C:\Users\me\AppData\Local\Programs\heroic\Heroic.exe";
var heroicTarget = new ShortcutTarget($"\"{HeroicExe}\"", "\"dir\"", "--no-gui ");
var selfTarget = new ShortcutTarget("\"C:\\Tools\\SteamLibraryHub\\SteamLibraryHub.exe\"", "\"C:\\Tools\\SteamLibraryHub\"", "play ");

string HeroicLibraryJson(params (string app, string title, bool installed, bool dlc, string? thirdParty)[] games)
{
    var list = games.Select(g => new Dictionary<string, object?>
    {
        ["app_name"] = g.app, ["title"] = g.title, ["is_installed"] = g.installed, ["runner"] = "legendary",
        ["install"] = new Dictionary<string, object?> { ["is_dlc"] = g.dlc },
        ["thirdPartyManagedApp"] = g.thirdParty,
        ["art_square"] = $"https://cdn1.epicgames.com/{g.app}/tall.jpg",
        ["art_cover"] = $"https://cdn1.epicgames.com/{g.app}/wide.jpg",
        ["art_logo"] = null,
    });
    return JsonSerializer.Serialize(new Dictionary<string, object> { ["library"] = list, ["__timestamp.library"] = "2026-12-10T00:00:00Z" });
}

// Epic library → LibraryGames as the sync builds them (no installed.json, no metadata).
List<LibraryGame> Lib(IEnumerable<EpicGame> epic) => EpicLibrary.FromHeroic(epic, null, _ => null, _ => null);

// ---------- CRC / ids ----------
Test("CRC-32 check value", () => Eq(0xCBF43926u, Crc32.Compute(Encoding.ASCII.GetBytes("123456789"))));

Test("Short id matches zlib reference (Heroic/BoilR formula)", () =>
{
    // python: zlib.crc32(('"C:\\...\\Heroic.exe"' + 'Fall Guys').encode()) | 0x80000000
    Eq(3847710549u, ShortcutIds.ShortId($"\"{HeroicExe}\"", "Fall Guys"));
});

Test("Signed vdf appid round-trips to the unsigned grid id", () =>
{
    uint id = ShortcutIds.ShortId("\"x.exe\"", "Game");
    Eq(id, ShortcutIds.FromVdf(ShortcutIds.VdfAppId("\"x.exe\"", "Game")));
    True(ShortcutIds.VdfAppId("\"x.exe\"", "Game") < 0, "stored appid should be negative (high bit set)");
});

// ---------- Binary VDF against a file written by Steam ----------
Test("Steam-written shortcuts.vdf: parse + serialize is byte-identical", () =>
{
    var bytes = File.ReadAllBytes(Fixture("shortcuts.vdf"));
    var file = BinaryVdf.Parse(bytes);
    True(BinaryVdf.Serialize(file).AsSpan().SequenceEqual(bytes), "round-trip differs");
});

Test("Steam-written shortcuts.vdf: existing entry is read correctly", () =>
{
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    Eq(1, sf.Entries.Count, "entries");
    var e = sf.Entries[0];
    Eq("Assassins Creed: Valhalla", e.GetString("AppName"));
    True(e.GetString("Exe").EndsWith("ACValhalla.exe\""), "exe");
    // Its grid image on disk is 3593710184p.png, so the stored appid must map to that id.
    Eq(3593710184u, ShortcutsFile.ShortIdOf(e), "grid id");
});

Test("Adding an entry keeps the existing one byte-for-byte", () =>
{
    var original = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    var before = EntryBytes(original.Entries[0]);
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    sf.Add(ShortcutsFile.NewEntry("Fall Guys", $"\"{HeroicExe}\"", "\"dir\"", HeroicInstall.LaunchOptionsFor("0a2d9f6403244d12969e11da6713137b"), "", 0));
    var reparsed = ShortcutsFile.Load(WriteTemp(sf.Serialize()));
    Eq(2, reparsed.Entries.Count);
    Eq("0", reparsed.Entries[0].Key); Eq("1", reparsed.Entries[1].Key);
    True(EntryBytes(reparsed.Entries[0]).AsSpan().SequenceEqual(before), "existing entry changed");
    var added = reparsed.Entries[1];
    Eq("Fall Guys", added.GetString("AppName"));
    Eq(3847710549u, ShortcutsFile.ShortIdOf(added));
    Eq("--no-gui \"heroic://launch?appName=0a2d9f6403244d12969e11da6713137b&runner=legendary\"", added.GetString("LaunchOptions"));
});

Test("Garbage input is refused, not half-parsed", () =>
{
    bool threw = false;
    try { BinaryVdf.Parse(new byte[] { 0x00, (byte)'s', 0x00, 0x05, (byte)'k', 0x00 }); } catch (InvalidDataException) { threw = true; }
    True(threw, "expected InvalidDataException");
});

// ---------- Heroic library ----------
Test("Heroic library cache is parsed; http-only image urls kept", () =>
{
    var json = HeroicLibraryJson(("a", "Game A", true, false, null), ("b", "DLC B", false, true, null));
    var lib = HeroicInstall.ParseLibrary(json);
    Eq(2, lib.Count);
    True(lib[0].IsInstalled && !lib[0].IsDlc, "A flags");
    True(lib[1].IsDlc, "B is DLC");
    Eq("https://cdn1.epicgames.com/a/tall.jpg", lib[0].ArtSquare);
    Eq(null, lib[0].ArtLogo);
});

Test("Heroic shortcut detection matches Heroic's own rule", () =>
{
    var lo = HeroicInstall.LaunchOptionsFor("Sugar");
    True(HeroicInstall.IsHeroicShortcutFor(lo, "Sugar"), "own format");
    True(!HeroicInstall.IsHeroicShortcutFor(lo, "Suga"), "prefix must not match");
    True(HeroicInstall.IsHeroicShortcutFor("--no-gui \"heroic://launch/legendary/Sugar\"", "Sugar"), "old format");
    Eq("Sugar", HeroicInstall.AppNameFromHeroicShortcut(lo));
});

// ---------- Planning ----------
Test("Plan: adds owned + uninstalled games, skips DLC, third-party and existing", () =>
{
    var lib = HeroicInstall.ParseLibrary(HeroicLibraryJson(
        ("fallguys", "Fall Guys", false, false, null),
        ("hades", "Hades", true, false, null),
        ("dlc1", "Hades Soundtrack", false, true, null),
        ("anno", "Anno 1800", false, false, "ubisoftconnect"),
        ("control", "Control", true, false, null)));
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    sf.Add(ShortcutsFile.NewEntry("Hades", "\"other.exe\"", "\"d\"", HeroicInstall.LaunchOptionsFor("hades"), "", 0));
    sf.Add(ShortcutsFile.NewEntry("Control (EGS)", "\"com.epicgames.launcher://apps/ns%3Aid%3Acontrol?action=launch&silent=true\"", "\"d\"", "", "", 0));
    var epicOnly = Sync.Plan(Lib(lib), sf, new SyncOptions { Sources = new HashSet<GameSource> { GameSource.Epic } }, heroicTarget);
    Eq("Fall Guys", string.Join(",", epicOnly.ToAdd.Select(g => g.Title)), "Epic only: Anno (run by Ubisoft Connect) left out");
    Eq(1, epicOnly.Existing.Count, "existing heroic");
    Eq(1, epicOnly.Skipped.Count, "skipped (control via EGS)");
    var all = Sync.Plan(Lib(lib), sf, new SyncOptions(), heroicTarget);
    Eq("Anno 1800,Fall Guys", string.Join(",", all.ToAdd.Select(g => g.Title)), "all launchers: Anno comes with Ubisoft Connect");
    Eq(GameSource.Ubisoft, all.ToAdd[0].Source);
    Eq("heroic://launch?appName=anno&runner=legendary", all.ToAdd[0].LaunchUrl, "an Epic purchase keeps Heroic's link");
});

Test("Plan: prune removes only Heroic Epic shortcuts not in the library", () =>
{
    var lib = HeroicInstall.ParseLibrary(HeroicLibraryJson(("hades", "Hades", true, false, null)));
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    sf.Add(ShortcutsFile.NewEntry("Gone", "\"h.exe\"", "\"d\"", HeroicInstall.LaunchOptionsFor("gone"), "", 0));
    Eq(0, Sync.Plan(Lib(lib), sf, new SyncOptions(), heroicTarget).ToRemove.Count, "no prune by default");
    var plan = Sync.Plan(Lib(lib), sf, new SyncOptions { Prune = true }, heroicTarget);
    Eq("Gone", string.Join(",", plan.ToRemove.Select(e => e.Entry.GetString("AppName"))));
});

// ---------- Collections against Steam's real file format (anonymized sample) ----------
string CollectionValue(string json, string name)
{
    using var d = JsonDocument.Parse(json);
    foreach (var item in d.RootElement.EnumerateArray())
    {
        var e = item[1];
        if (!e.TryGetProperty("value", out var v)) continue;
        var root = JsonDocument.Parse(v.GetString()!).RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("name", out var n) && n.GetString() == name)
            return v.GetString()!;
    }
    return "";
}
JsonElement CollectionEntry(string json, string fullKey)
{
    var d = JsonDocument.Parse(json);
    foreach (var item in d.RootElement.EnumerateArray()) if (item[0].GetString() == fullKey) return item[1].Clone();
    throw new Exception($"{fullKey} not found");
}

Test("Collections: adds ours with a version, leaves every other entry untouched, replaces on re-run", () =>
{
    var original = File.ReadAllText(Fixture("collections.json"));
    var c1 = Collections.Parse(original, 1800000000)!;
    c1.SetOwnCollection("Epic Games", new uint[] { 3847710549u });
    var once = c1.ToJson();
    var c2 = Collections.Parse(once, 1800000001)!;
    c2.SetOwnCollection("Epic Games", new uint[] { 3847710549u, 3000000001u });
    var twice = c2.ToJson();
    using var a = JsonDocument.Parse(original);
    using var c = JsonDocument.Parse(twice);
    Eq(a.RootElement.GetArrayLength() + 1, c.RootElement.GetArrayLength(), "exactly one entry added");
    for (int i = 0; i < a.RootElement.GetArrayLength(); i++)
        Eq(a.RootElement[i].GetRawText(), c.RootElement[i].GetRawText(), $"entry {i}");
    var entry = CollectionEntry(twice, "user-collections.heroicsync-RXBpYyBHYW1lcw");
    Eq("1800000001", entry.GetProperty("version").GetString(), "version = timestamp, like Steam ROM Manager");
    var value = JsonDocument.Parse(entry.GetProperty("value").GetString()!).RootElement;
    Eq(2, value.GetProperty("added").GetArrayLength());
});

Test("Collections: unchanged content is not rewritten", () =>
{
    var c1 = Collections.Parse(File.ReadAllText(Fixture("collections.json")), 1)!;
    c1.SetOwnCollection("Epic Games", new uint[] { 5u, 6u });
    var c2 = Collections.Parse(c1.ToJson(), 2)!;
    c2.SetOwnCollection("Epic Games", new uint[] { 6u, 5u });
    True(!c2.Changed, "same games in another order must not count as a change");
});

Test("Collections: fixes the collection Steam emptied in a synced library (in place, same position)", () =>
{
    var json = File.ReadAllText(Fixture("collections_synced.json"));
    True(CollectionValue(json, "Epic Games").Contains("\"added\":[]"), "fixture: Steam emptied it");
    var c = Collections.Parse(json, 1800000000)!;
    c.SetOwnCollection("Epic Games", new uint[] { 3150747864u });
    var updated = c.ToJson();
    using var before = JsonDocument.Parse(json);
    using var after = JsonDocument.Parse(updated);
    Eq(before.RootElement.GetArrayLength(), after.RootElement.GetArrayLength(), "replaced in place, not duplicated");
    True(CollectionValue(updated, "Epic Games").Contains("3150747864"), "game ids written");
});

Test("Collections: hide not-installed games from the user's dynamic \"Installed\" collection", () =>
{
    var json = File.ReadAllText(Fixture("collections_synced.json"));
    var original = JsonDocument.Parse(CollectionValue(json, "Installed")).RootElement;
    var originalRemoved = original.GetProperty("removed").EnumerateArray().Select(x => x.GetUInt32()).ToList();
    var filter = original.GetProperty("filterSpec").GetRawText();

    var c = Collections.Parse(json, 1800000000)!;
    // 3150747864 not installed, 2772242481 installed but currently excluded by us earlier
    Eq(1, c.SetExclusions("Installed", new uint[] { 3150747864u }, new uint[] { 3150747864u, 2772242481u }, dynamicOnly: true), "found the dynamic collection");
    var v = JsonDocument.Parse(CollectionValue(c.ToJson(), "Installed")).RootElement;
    var removed = v.GetProperty("removed").EnumerateArray().Select(x => x.GetUInt32()).ToList();
    True(removed.Contains(3150747864u), "uninstalled game excluded");
    foreach (var id in originalRemoved) True(removed.Contains(id), $"user's own exclusion {id} kept");
    Eq(filter, v.GetProperty("filterSpec").GetRawText(), "filter untouched");

    // Once installed, it comes back out of the exclusions; the user's own stay.
    var c2 = Collections.Parse(c.ToJson(), 1800000001)!;
    c2.SetExclusions("installed", Array.Empty<uint>(), new uint[] { 3150747864u, 2772242481u }, dynamicOnly: true); // name match ignores case
    var removed2 = JsonDocument.Parse(CollectionValue(c2.ToJson(), "Installed")).RootElement
        .GetProperty("removed").EnumerateArray().Select(x => x.GetUInt32()).ToList();
    True(!removed2.Contains(3150747864u), "installed game no longer excluded");
    Eq(originalRemoved.Count, removed2.Count, "user's exclusions unchanged");
    Eq(0, c.SetExclusions("No such collection", new uint[] { 1u }, new uint[] { 1u }), "missing collection reported");
    Eq(0, c.SetExclusions("Favorites", new uint[] { 1u }, new uint[] { 1u }, dynamicOnly: true), "static collections are not 'dynamic'");
});

Test("Collections: the user's own collection keeps its other fields; only value, timestamp and version change", () =>
{
    var json = File.ReadAllText(Fixture("collections_synced.json"));
    var before = CollectionEntry(json, "user-collections.uc-CBfMs2jZAet6");
    var c = Collections.Parse(json, 1800000000)!;
    c.SetExclusions("Installed", new uint[] { 3150747864u }, new uint[] { 3150747864u }, dynamicOnly: true);
    var after = CollectionEntry(c.ToJson(), "user-collections.uc-CBfMs2jZAet6");
    var keysBefore = before.EnumerateObject().Select(p => p.Name).ToList();
    var keysAfter = after.EnumerateObject().Select(p => p.Name).ToList();
    Eq(string.Join(",", keysBefore), string.Join(",", keysAfter), "same fields, same order");
    Eq("1800000000", after.GetProperty("version").GetString());
    Eq(1800000000L, after.GetProperty("timestamp").GetInt64());
});

TestAsync("Default sync keeps not-installed Epic games out of the dynamic \"Installed\" collection; installing brings them back", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    File.Copy(Fixture("collections_synced.json"), user.CollectionsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(
        ("fallguys", "Fall Guys", false, false, null), ("hades", "Hades", false, false, null)));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    var heroic = HeroicInstall.Locate(exe, heroicData);
    Directory.CreateDirectory(heroic.LegendaryConfigDir);
    File.WriteAllText(heroic.InstalledJsonPath, "{\"hades\": {\"app_name\": \"hades\", \"install_path\": \"C:\\\\Games\\\\Hades\", \"executable\": \"Hades.exe\"}}");
    var steam = new SteamInstall(Path.Combine(root, "Steam"));
    var opts = new SyncOptions { Artwork = false, StoreNotes = false, StateDir = Path.Combine(root, "state"), SteamRunning = () => false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "b") };

    var userOwn = JsonDocument.Parse(CollectionValue(File.ReadAllText(user.CollectionsPath), "Installed")).RootElement
        .GetProperty("removed").EnumerateArray().Select(x => x.GetUInt32()).Append(1234567u).ToList();
    { // give the user one exclusion of their own, which must survive every sync
        var c0 = Collections.Parse(File.ReadAllText(user.CollectionsPath), 1)!;
        c0.SetExclusions("Installed", new uint[] { 1234567u }, new uint[] { 1234567u }, dynamicOnly: true);
        File.WriteAllText(user.CollectionsPath, c0.ToJson());
    }
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    uint fall = ShortcutIds.ShortId($"\"{exe}\"", "Fall Guys"), hades = ShortcutIds.ShortId($"\"{exe}\"", "Hades");
    List<uint> Removed() => JsonDocument.Parse(CollectionValue(File.ReadAllText(user.CollectionsPath), "Installed")).RootElement
        .GetProperty("removed").EnumerateArray().Select(x => x.GetUInt32()).ToList();
    True(Removed().Contains(fall), "not-installed game kept out of Installed");
    True(!Removed().Contains(hades), "installed game stays in Installed");

    // Fall Guys gets installed (e.g. from Steam): the next sync lets it back in.
    File.WriteAllText(heroic.InstalledJsonPath, "{\"hades\": {\"app_name\": \"hades\", \"install_path\": \"C:\\\\Games\\\\Hades\", \"executable\": \"Hades.exe\"}, \"fallguys\": {\"app_name\": \"fallguys\", \"install_path\": \"C:\\\\Games\\\\FG\", \"executable\": \"FG.exe\"}}");
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    True(!Removed().Contains(fall), "installed game is back in Installed");
    Eq(string.Join(",", userOwn.OrderBy(x => x)), string.Join(",", Removed().OrderBy(x => x)), "the user's own exclusions are untouched");

    // Opt out leaves the collection alone.
    var before = File.ReadAllText(user.CollectionsPath);
    File.WriteAllText(heroic.InstalledJsonPath, "{}");
    Eq(0, await Sync.RunAsync(heroic, steam, user, new SyncOptions { Artwork = false, StoreNotes = false, StateDir = Path.Combine(root, "state"), SteamRunning = () => false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "b"), HideUninstalledInInstalled = false }));
    Eq(CollectionValue(before, "Installed"), CollectionValue(File.ReadAllText(user.CollectionsPath), "Installed"), "opt-out leaves Installed alone");
});

// ---------- Retargeting a library synced by Heroic's "Add to Steam" (24 shortcuts) ----------
Test("Synced library: retargets all Heroic shortcuts to this tool, ids follow, Heroic still recognises them", () =>
{
    var sf = ShortcutsFile.Load(Fixture("shortcuts_synced.vdf"));
    var heroicOnes = sf.Entries.Where(e => HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions")) is not null).ToList();
    Eq(24, heroicOnes.Count, "fixture");
    var lib = heroicOnes.Select(e => new EpicGame(HeroicInstall.AppNameFromHeroicShortcut(e.GetString("LaunchOptions"))!,
        e.GetString("AppName"), false, false, null, null, null, null)).ToList();

    var plan = Sync.Plan(Lib(lib), sf, new SyncOptions(), selfTarget);
    Eq(0, plan.ToAdd.Count, "nothing new");
    Eq(24, plan.ToUpdate.Count, "all move to the tool");

    var e0 = plan.ToUpdate[0].Entry;
    var app = HeroicInstall.AppNameFromHeroicShortcut(e0.GetString("LaunchOptions"))!;
    ShortcutsFile.Retarget(e0, selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor(app));
    Eq(ShortcutIds.ShortId(selfTarget.Exe, e0.GetString("AppName")), ShortcutsFile.ShortIdOf(e0), "id from new exe");
    True(HeroicInstall.IsHeroicShortcutFor(e0.GetString("LaunchOptions"), app), "Heroic's own duplicate check still matches");
    Eq($"play \"heroic://launch?appName={app}&runner=legendary\"", e0.GetString("LaunchOptions"));

    // The non-Heroic shortcut (Valhalla) is untouched.
    var valhalla = sf.Entries.First(e => e.GetString("AppName") == "Assassins Creed: Valhalla");
    Eq(3593710184u, ShortcutsFile.ShortIdOf(valhalla));
    // After retargeting, planning again finds nothing to do.
    foreach (var (g, e) in plan.ToUpdate.Skip(1))
        ShortcutsFile.Refresh(e, g.Title, selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor(g.Key));
    Eq(0, Sync.Plan(Lib(lib), sf, new SyncOptions(), selfTarget).ToUpdate.Count, "idempotent");
    var reparsed = ShortcutsFile.Load(WriteTemp(sf.Serialize()));
    Eq(25, reparsed.Entries.Count, "all entries survive a write");
});

Test("Re-sync re-applies everything: new Epic title, switched-off overlay, other program", () =>
{
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    var e = ShortcutsFile.NewEntry("Old Title", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor("hades"), "", 0);
    e.Get("AllowOverlay")!.NumberValue = 0;
    e.Get("IsHidden")!.NumberValue = 1;      // the user's choice: must survive
    e.Get("LastPlayTime")!.NumberValue = 42;  // Steam's data: must survive
    sf.Add(e);
    var lib = HeroicInstall.ParseLibrary(HeroicLibraryJson(("hades", "Hades", true, false, null)));
    var plan = Sync.Plan(Lib(lib), sf, new SyncOptions(), selfTarget);
    Eq(1, plan.ToUpdate.Count, "outdated entry found");
    ShortcutsFile.Refresh(plan.ToUpdate[0].Entry, "Hades", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor("hades"));
    Eq("Hades", e.GetString("AppName"));
    Eq(1L, e.Get("AllowOverlay")!.NumberValue);
    Eq(1L, e.Get("IsHidden")!.NumberValue, "hidden kept");
    Eq(42L, e.Get("LastPlayTime")!.NumberValue, "last played kept");
    Eq(ShortcutIds.ShortId(selfTarget.Exe, "Hades"), ShortcutsFile.ShortIdOf(e), "id follows the new name");
    Eq(0, Sync.Plan(Lib(lib), sf, new SyncOptions(), selfTarget).ToUpdate.Count, "nothing left to do");
});

TestAsync("Images: every sync checks each one; source changes refresh it; images you changed in Steam are kept", async () =>
{
    // tiny local web server standing in for Epic's image CDN
    int port = 18000 + Random.Shared.Next(2000);
    using var listener = new System.Net.HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    listener.Start();
    byte[] Jpg(byte tag) => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, tag };
    var serving = Task.Run(async () =>
    {
        while (listener.IsListening)
        {
            System.Net.HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch { break; }
            var body = Jpg((byte)ctx.Request.Url!.AbsolutePath.Length);
            ctx.Response.OutputStream.Write(body); ctx.Response.Close();
        }
    });
    string U(string path) => $"http://127.0.0.1:{port}/{path}";

    var dir = Directory.CreateTempSubdirectory("art-").FullName;
    var stateDir = Directory.CreateTempSubdirectory("state-").FullName;
    File.WriteAllBytes(Path.Combine(dir, "7p.jpg"), new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 99 }); // from an older version, no record

    var state = ArtworkState.Load(stateDir, "1");
    using (var art = new Artwork(dir, state))
    {
        var r = await art.RefreshAsync(7, U("tall.jpg"), U("wide.jpg"), null, CancellationToken.None);
        Eq(4, r.Written, "first sync: all four written, the old unrecorded one adopted and refreshed");
    }
    state.Save();
    Eq(9, File.ReadAllBytes(Path.Combine(dir, "7p.jpg"))[4], "refreshed from the source (the server tags it with the path length, 9)");

    state = ArtworkState.Load(stateDir, "1");
    using (var art = new Artwork(dir, state))
    {
        var r = await art.RefreshAsync(7, U("tall.jpg"), U("wide.jpg"), null, CancellationToken.None);
        Eq(4, r.Unchanged, "same sources: nothing downloaded again");

        File.WriteAllBytes(Path.Combine(dir, "7_hero.jpg"), new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 200 }); // you changed it in Steam
        r = await art.RefreshAsync(7, U("tall-new.jpg"), U("wide.jpg"), null, CancellationToken.None);
        Eq(1, r.Written, "portrait source changed: refreshed");
        Eq(1, r.KeptCustom, "your hero image kept");
        Eq(200, File.ReadAllBytes(Path.Combine(dir, "7_hero.jpg"))[4]);

        r = await new Artwork(dir, state, forceDownload: true).RefreshAsync(7, U("tall-new.jpg"), U("wide.jpg"), null, CancellationToken.None);
        Eq(3, r.Written, "--redownload-images: all of ours again");
        Eq(1, r.KeptCustom, "...but still not yours");
    }
    state.Save();

    state = ArtworkState.Load(stateDir, "1");
    state.Rename(new[] { (7u, 8u) });
    True(state.Get("8p") is not null && state.Get("7p") is null, "records follow an id change");
    listener.Stop();
});

Test("Grid images follow a changed id and never overwrite", () =>
{
    var dir = Directory.CreateTempSubdirectory("grid-").FullName;
    File.WriteAllText(Path.Combine(dir, "100p.jpg"), "p");
    File.WriteAllText(Path.Combine(dir, "100_logo.png"), "l");
    File.WriteAllText(Path.Combine(dir, "100_hero.jpg"), "old hero");
    File.WriteAllText(Path.Combine(dir, "200_hero.png"), "user's hero");
    Eq(1, Sync.MoveGridImages(dir, new[] { (100u, 200u) }));
    True(File.Exists(Path.Combine(dir, "200p.jpg")) && File.Exists(Path.Combine(dir, "200_logo.png")), "moved");
    Eq("user's hero", File.ReadAllText(Path.Combine(dir, "200_hero.png")), "existing image kept");
});

// ---------- End to end on a fake Steam + Heroic folder ----------
TestAsync("End to end: writes shortcuts + collection, backs up, second run changes nothing", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var steamRoot = Path.Combine(root, "Steam");
    var user = new SteamUser("12345678", Path.Combine(steamRoot, "userdata", "12345678"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    File.Copy(Fixture("collections.json"), user.CollectionsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(
        ("fallguys", "Fall Guys", false, false, null), ("hades", "Hades", true, false, null)));
    var exe = Path.Combine(root, "heroic-app", "Heroic.exe");
    Directory.CreateDirectory(Path.GetDirectoryName(exe)!); File.WriteAllText(exe, "");

    var heroic = HeroicInstall.Locate(exe, heroicData);
    var steam = new SteamInstall(steamRoot);
    Directory.CreateDirectory(heroic.LegendaryConfigDir);
    File.WriteAllText(heroic.InstalledJsonPath, "{\"hades\": {\"app_name\": \"hades\", \"install_path\": \"C:\\\\Games\\\\Hades\", \"executable\": \"Hades.exe\"}}");
    var opts = new SyncOptions { Artwork = false, StoreNotes = false, StateDir = Path.Combine(root, "state"), SteamRunning = () => false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "backups") }; // "Installed" is handled by default

    Eq(0, await Sync.RunAsync(heroic, steam, user, opts), "exit code");
    var collFirst = File.ReadAllText(user.CollectionsPath);
    var hadesId = ShortcutIds.ShortId($"\"{exe}\"", "Hades");
    var fallId = ShortcutIds.ShortId($"\"{exe}\"", "Fall Guys");
    True(CollectionValue(collFirst, "Epic Games").Contains(hadesId.ToString()) && CollectionValue(collFirst, "Epic Games").Contains(fallId.ToString()), "both in Epic Games");
    Eq("", CollectionValue(collFirst, "Epic Games - Installed"), "no extra collections");
    Eq("", CollectionValue(collFirst, "Epic Games - Not installed"), "no extra collections");
    True(CollectionValue(collFirst, "Installed").Contains(fallId.ToString()), "Fall Guys excluded from the user's Installed");
    True(!CollectionValue(collFirst, "Installed").Contains(hadesId.ToString()), "Hades (installed) not excluded");
    var sf = ShortcutsFile.Load(user.ShortcutsPath);
    Eq("Assassins Creed: Valhalla,Fall Guys,Hades", string.Join(",", sf.Entries.Select(e => e.GetString("AppName"))));
    True(Directory.GetFiles(Path.Combine(root, "backups"), "shortcuts.vdf", SearchOption.AllDirectories).Length == 1, "backup made");
    var afterFirst = File.ReadAllBytes(user.ShortcutsPath);
    var collAfterFirst = File.ReadAllText(user.CollectionsPath);

    Eq(0, await Sync.RunAsync(heroic, steam, user, opts), "second exit code");
    True(File.ReadAllBytes(user.ShortcutsPath).AsSpan().SequenceEqual(afterFirst), "second run must not change shortcuts");
    var coll = File.ReadAllText(user.CollectionsPath);
    Eq(collAfterFirst, coll, "second run must not rewrite the collection");
    Eq(2, System.Text.RegularExpressions.Regex.Matches(coll, "\\[\"user-collections.heroicsync-").Count, "Epic Games + Steam, no duplicates");
});

TestAsync("Dry run writes nothing", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(user.ConfigDir);
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(("a", "A", false, false, null)));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    var before = File.ReadAllBytes(user.ShortcutsPath);
    Eq(0, await Sync.RunAsync(HeroicInstall.Locate(exe, heroicData), new SteamInstall(Path.Combine(root, "Steam")), user,
        new SyncOptions { DryRun = true, StoreNotes = false, StateDir = Path.Combine(root, "state"), SteamRunning = () => false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "b") }));
    True(File.ReadAllBytes(user.ShortcutsPath).AsSpan().SequenceEqual(before), "file changed in dry run");
    True(!Directory.Exists(Path.Combine(root, "b")), "backup folder created in dry run");
});

Test("Image type sniffing", () =>
{
    Eq(".png", Artwork.SniffExtension(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }));
    Eq(".jpg", Artwork.SniffExtension(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }));
    Eq("", Artwork.SniffExtension(Encoding.ASCII.GetBytes("<html>error</html>")));
});

// ---------- Steam Store links ----------
const string GamesDbAbzu = """{"title":{"*":"ABZU"},"game":{"releases":[{"platform_id":"gog","external_id":"1622602219"},{"platform_id":"steam","external_id":"384190"},{"platform_id":"steam","external_id":"steam_384190"}]}}""";

Test("Steam id from GOG GamesDB (ABZU's real answer: 384190) and from an exact Steam Store search match", () =>
{
    Eq((uint?)384190u, SteamStore.FromGamesDb(GamesDbAbzu));
    Eq((uint?)null, SteamStore.FromGamesDb("{}"));
    var search = """{"total":2,"items":[{"type":"app","name":"The Lord of the Rings: Return to Moria™ - Soundtrack","id":111},{"type":"app","name":"The Lord of the Rings: Return to Moria™","id":2933130}]}""";
    Eq((uint?)2933130u, SteamStore.FromStoreSearch(search, "The Lord of The Rings: Return to Moria™"), "case, ™ and punctuation ignored; soundtrack not taken");
    Eq((uint?)null, SteamStore.FromStoreSearch(search, "Return to Moria"), "no partial matches");
});

TestAsync("Steam id lookup: GamesDB first, store search second, results remembered, outages not remembered", async () =>
{
    var stateDir = Directory.CreateTempSubdirectory("store-").FullName;
    var calls = new List<string>();
    bool online = true;
    Task<string?> Fake(string url, CancellationToken _)
    {
        calls.Add(url);
        if (!online) return Task.FromResult<string?>(null);
        if (url.Contains("gamesdb") && url.EndsWith("/Curry")) return Task.FromResult<string?>(GamesDbAbzu);
        if (url.Contains("gamesdb")) return Task.FromResult<string?>("{}");
        if (url.Contains("storesearch") && url.Contains("Hades")) return Task.FromResult<string?>("""{"items":[{"type":"app","name":"Hades","id":1145360}]}""");
        return Task.FromResult<string?>("""{"items":[]}""");
    }
    using (var store = new SteamStore(stateDir, Fake))
    {
        Eq((uint?)384190u, await store.ResolveAsync("Curry", "ABZU", default));
        Eq((uint?)1145360u, await store.ResolveAsync("Min", "Hades", default), "found by title");
        Eq((uint?)null, await store.ResolveAsync("EpicOnly", "Some Epic Exclusive", default));
        online = false;
        Eq((uint?)null, await store.ResolveAsync("Offline", "Whatever", default));
        store.Save();
    }
    calls.Clear(); online = true;
    using (var store = new SteamStore(stateDir, Fake))
    {
        Eq((uint?)384190u, await store.ResolveAsync("Curry", "ABZU", default));
        Eq((uint?)null, await store.ResolveAsync("EpicOnly", "Some Epic Exclusive", default));
        Eq(0, calls.Count, "remembered answers need no web lookup");
        await store.ResolveAsync("Offline", "Whatever", default);
        True(calls.Count > 0, "a lookup that failed because offline is tried again");
    }
});

Test("Steam notes: file name, new note, update, up to date, user's notes kept, unknown files untouched", () =>
{
    // Steam's own rule (its GameNotesCloudStore): ASCII punctuation and spaces become "_", ™ and accents stay.
    Eq("notes_shortcut_The_Lord_of_The_Rings__Return_to_Moria™", SteamNotes.FileName("The Lord of The Rings: Return to Moria™"));
    Eq("notes_shortcut_Pok_mon_é_{x}~", SteamNotes.FileName(" Pok'mon é {x}~ "));
    Eq("notes_shortcut_ABZU", SteamNotes.FileName("ABZU"));
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(null, 2933130, 100, out var created));
    var note = JsonDocument.Parse(created!).RootElement.GetProperty("notes")[0];
    Eq("Steam Store", note.GetProperty("title").GetString());
    Eq("[p]Steam Store: [url=\"https://store.steampowered.com/app/2933130/\"]https://store.steampowered.com/app/2933130/[/url][/p]", note.GetProperty("content").GetString());
    Eq(100L, note.GetProperty("time_created").GetInt64());

    Eq(SteamNotes.Result.UpToDate, SteamNotes.Apply(created, 2933130, 200, out _));
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(created, 1, 300, out var changed), "different Steam id: updated");
    Eq(1, JsonDocument.Parse(changed!).RootElement.GetProperty("notes").GetArrayLength(), "updated in place");

    var userFile = """{"notes":[{"id":"abc","ordinal":0,"time_created":5,"time_modified":5,"title":"My tips","content":"[p]use the bow[/p]"}]}""";
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(userFile, 2933130, 400, out var merged));
    var notes = JsonDocument.Parse(merged!).RootElement.GetProperty("notes");
    Eq(2, notes.GetArrayLength());
    Eq("My tips", notes[0].GetProperty("title").GetString(), "user's note first and unchanged");
    Eq("[p]use the bow[/p]", notes[0].GetProperty("content").GetString());
    Eq(1, notes[1].GetProperty("ordinal").GetInt32());

    Eq(SteamNotes.Result.Write, SteamNotes.Apply(null, SteamNotes.SearchContent("Rock & Roll: Game™"), 500, out var search));
    Eq("[p]Steam Store search: [url=\"https://store.steampowered.com/search/?term=Rock%20%26%20Roll%3A%20Game%E2%84%A2\"]https://store.steampowered.com/search/?term=Rock%20%26%20Roll%3A%20Game%E2%84%A2[/url][/p]",
        JsonDocument.Parse(search!).RootElement.GetProperty("notes")[0].GetProperty("content").GetString());
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(search, 7, 600, out var found), "search link replaced once the game is found");
    Eq(1, JsonDocument.Parse(found!).RootElement.GetProperty("notes").GetArrayLength());
    Eq(SteamNotes.Content(7), JsonDocument.Parse(found!).RootElement.GetProperty("notes")[0].GetProperty("content").GetString());
    Eq(SteamNotes.Result.Unreadable, SteamNotes.Apply("not json", 1, 1, out _));
    Eq(SteamNotes.Result.Unreadable, SteamNotes.Apply("""{"something":"else"}""", 1, 1, out _));
});

TestAsync("Sync writes a Steam Store note for every game (page link or store search), and nothing more on the next run", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(user.ConfigDir);
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(
        ("Curry", "ABZU", false, false, null), ("EpicOnly", "Epic Exclusive", false, false, null)));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    Task<string?> Fake(string url, CancellationToken _) =>
        Task.FromResult<string?>(url.Contains("gamesdb") && url.EndsWith("/Curry") ? GamesDbAbzu : url.Contains("gamesdb") ? "{}" : """{"items":[]}""");
    var opts = new SyncOptions { Artwork = false, HttpGet = Fake, StateDir = Path.Combine(root, "state"), SteamRunning = () => false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "b") };
    var heroic = HeroicInstall.Locate(exe, heroicData);
    var steam = new SteamInstall(Path.Combine(root, "Steam"));

    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    var files = Directory.GetFiles(user.NotesDir).Select(Path.GetFileName).ToList();
    Eq("notes_shortcut_ABZU,notes_shortcut_Epic_Exclusive", string.Join(",", files.Order(StringComparer.Ordinal)), "a note for every synced game");
    string NoteContent(string file) => JsonDocument.Parse(File.ReadAllText(Path.Combine(user.NotesDir, file)))
        .RootElement.GetProperty("notes")[0].GetProperty("content").GetString()!;
    Eq(SteamNotes.Content(384190), NoteContent("notes_shortcut_ABZU"), "sold on Steam: link to its store page");
    Eq("[p]Steam Store search: [url=\"https://store.steampowered.com/search/?term=Epic%20Exclusive\"]https://store.steampowered.com/search/?term=Epic%20Exclusive[/url][/p]",
        NoteContent("notes_shortcut_Epic_Exclusive"), "not found on Steam: link to the store search");
    var stamp = File.GetLastWriteTimeUtc(Path.Combine(user.NotesDir, "notes_shortcut_ABZU"));
    var stampSearch = File.GetLastWriteTimeUtc(Path.Combine(user.NotesDir, "notes_shortcut_Epic_Exclusive"));
    Thread.Sleep(20);
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    Eq(stamp, File.GetLastWriteTimeUtc(Path.Combine(user.NotesDir, "notes_shortcut_ABZU")), "second run: note not rewritten");
    Eq(stampSearch, File.GetLastWriteTimeUtc(Path.Combine(user.NotesDir, "notes_shortcut_Epic_Exclusive")), "second run: search note not rewritten");
});

Test("Steam notes: shortcut_name written as Steam does, and added to an older note", () =>
{
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(null, 384190, 100, out var created, " ABZU "));
    var root = JsonDocument.Parse(created!).RootElement;
    Eq("ABZU", root.GetProperty("shortcut_name").GetString());
    Eq("ABZU", root.GetProperty("notes")[0].GetProperty("shortcut_name").GetString());
    Eq(SteamNotes.Result.UpToDate, SteamNotes.Apply(created, 384190, 200, out _, "ABZU"));
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(null, 384190, 100, out var old), "0.7.1 note, no shortcut_name");
    Eq(SteamNotes.Result.Write, SteamNotes.Apply(old, 384190, 300, out var fixedNote, "ABZU"), "older note gets the name");
    Eq("ABZU", JsonDocument.Parse(fixedNote!).RootElement.GetProperty("shortcut_name").GetString());
    True(SteamNotes.OnlyOurNote(created!), "only our note");
    True(!SteamNotes.OnlyOurNote("""{"notes":[{"id":"abc"},{"id":"heroicsync-steam-store"}]}"""), "user's note too");
});

TestAsync("Sync: a 0.7.1 notes file under the old name (™ dropped) is replaced by one under Steam's name", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(user.ConfigDir);
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(("moria", "Return to Moria™", false, false, null)));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    Directory.CreateDirectory(user.NotesDir);
    SteamNotes.Apply(null, 5, 1, out var oldJson);
    File.WriteAllText(Path.Combine(user.NotesDir, "notes_shortcut_Return_to_Moria_"), oldJson);
    bool closed = false;
    var opts = new SyncOptions { Artwork = false, HttpGet = (_, _) => Task.FromResult<string?>("{}"), StateDir = Path.Combine(root, "state"),
        SteamRunning = () => !closed, RestartSteam = false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "b") };
    var heroic = HeroicInstall.Locate(exe, heroicData);
    var steam = new SteamInstall(Path.Combine(root, "Steam"));
    Eq(2, await Sync.RunAsync(heroic, steam, user, opts), "notes to write while Steam is open: asks to close Steam");
    closed = true;
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    var files = Directory.GetFiles(user.NotesDir).Select(Path.GetFileName).ToList();
    Eq("notes_shortcut_Return_to_Moria™", string.Join(",", files), "old misnamed file removed");
});

Test("Collections: the \"Steam\" collection is dynamic, takes every shortcut out, and is refreshed", () =>
{
    var c = Collections.Parse(File.ReadAllText(Fixture("collections.json")), 1)!;
    c.SetOwnDynamicCollection("Steam", new uint[] { 3000000001u, 3000000002u });
    True(c.Changed, "created");
    var v = JsonDocument.Parse(CollectionValue(c.ToJson(), "Steam")).RootElement;
    Eq("3000000001,3000000002", string.Join(",", v.GetProperty("removed").EnumerateArray().Select(x => x.GetUInt32())));
    Eq(0, v.GetProperty("added").GetArrayLength());
    var groups = v.GetProperty("filterSpec").GetProperty("filterGroups");
    Eq(9, groups.GetArrayLength(), "dynamic");
    Eq("1", string.Join(",", groups[0].GetProperty("rgOptions").EnumerateArray().Select(x => x.GetUInt32())),
        "filter asks for games: Steam lists nothing in a dynamic collection with an empty filter");
    for (int g = 1; g < 9; g++) Eq(0, groups[g].GetProperty("rgOptions").GetArrayLength(), $"group {g} empty");
    var c2 = Collections.Parse(c.ToJson(), 2)!;
    c2.SetOwnDynamicCollection("Steam", new uint[] { 3000000002u, 3000000001u });
    True(!c2.Changed, "same shortcuts: unchanged");
    c2.SetOwnDynamicCollection("Steam", new uint[] { 3000000001u, 3000000002u, 3000000003u });
    True(c2.Changed, "a new shortcut is taken out too");

    // 0.8.0 wrote an empty filter, which shows an empty collection: the next sync repairs it
    var broken = c.ToJson().Replace("\\\"rgOptions\\\":[1]", "\\\"rgOptions\\\":[]");
    True(broken != c.ToJson(), "test set-up: filter emptied");
    var c3 = Collections.Parse(broken, 3)!;
    c3.SetOwnDynamicCollection("Steam", new uint[] { 3000000001u, 3000000002u });
    True(c3.Changed, "empty filter from 0.8.0 is rewritten");
});

Test("Epic install: the folder window picks the install folder; closing it falls back to the console", () =>
{
    var root = Path.Combine(Path.GetTempPath(), "hss-installdir-" + Guid.NewGuid().ToString("N"));
    string def = Path.Combine(root, "Heroic"), other = Path.Combine(root, "Other");
    string? seenInitial = null;
    var outp = new StringWriter();
    // picked in the window
    Eq(other, Launcher.ChooseInstallFolder("ABZU", def, 0, (t, init) => { seenInitial = init; return other; },
        new StringReader(""), outp, _ => -1));
    Eq(def, seenInitial, "the window opens on Heroic's folder");
    True(Directory.Exists(other), "folder created");
    // window closed, Enter: Heroic's folder
    Eq(def, Launcher.ChooseInstallFolder("ABZU", def, 0, (_, _) => null, new StringReader("\n"), outp, _ => -1));
    // window closed, B opens it again, then a folder is picked
    int opened = 0;
    Eq(other, Launcher.ChooseInstallFolder("ABZU", def, 0, (_, _) => ++opened == 1 ? null : other,
        new StringReader("b\n"), outp, _ => -1));
    Eq(2, opened, "window opened twice");
    // typed path, quoted
    Eq(other, Launcher.ChooseInstallFolder("ABZU", def, 0, (_, _) => null, new StringReader($"\"{other}\"\n"), outp, _ => -1));
    // Q cancels; a relative path is refused
    Eq(null, Launcher.ChooseInstallFolder("ABZU", def, 0, (_, _) => null, new StringReader("Games\nq\n"), outp, _ => -1));
    // not enough space where you picked: asked again
    Eq(def, Launcher.ChooseInstallFolder("ABZU", def, 100, (_, _) => other, new StringReader("\n"), outp,
        p => p == other ? 10 : 1000));
    True(outp.ToString().Contains("Not enough space"), "space message");
    Directory.Delete(root, true);
});

Test("Installed collection: a game installed from Steam goes into \"Installed\" right away", () =>
{
    var root = Path.Combine(Path.GetTempPath(), "hss-installed-" + Guid.NewGuid().ToString("N"));
    var user = new SteamUser("123", Path.Combine(root, "userdata", "123"));
    Directory.CreateDirectory(Path.GetDirectoryName(user.CollectionsPath)!);
    var sc = ShortcutsFile.CreateEmpty();
    sc.Add(ShortcutsFile.NewEntry("Hades", "C:\\x\\SteamLibraryHub.exe", "", "play \"heroic://launch?appName=hades&runner=legendary\"", icon: "", lastPlayTime: 0));
    File.WriteAllBytes(user.ShortcutsPath, sc.Serialize());
    uint id = ShortcutsFile.ShortIdOf(sc.Entries[0]);
    // a dynamic "Installed" collection that kept the game out while it wasn't installed
    var json = File.ReadAllText(Fixture("collections.json")).Replace("[320,3877729014,340,360,4056832670,2871589339]", $"[320,{id}]");
    File.WriteAllText(user.CollectionsPath, json);
    var steam = new SteamInstall(root);

    Eq(id, InstalledCollection.ShortcutsOf(steam, "epic:hades").Single().ShortcutId);
    Eq(null, InstalledCollection.Updated(json, new[] { 999u }, installed: true, 1), "a game not kept out: nothing to do");

    // Steam closed: written without asking, and no restart
    var outp = new StringWriter();
    True(!InstalledCollection.UpdateAfterInstall("Hades", "epic:hades", new StringReader(""), outp, () => false, steam), "no restart");
    Eq(null, InstalledCollection.Updated(File.ReadAllText(user.CollectionsPath), new[] { id }, true, 3), "game now let in");
    True(File.ReadAllText(user.CollectionsPath).Contains("\\\"removed\\\":[320]"), "other games stay out");
    True(outp.ToString().Contains("is now in your \"Installed\" collection"), "message");

    // Steam open and you say no: nothing changes
    File.WriteAllText(user.CollectionsPath, json);
    True(!InstalledCollection.UpdateAfterInstall("Hades", "epic:hades", new StringReader("n\n"), outp, () => true, steam), "declined");
    Eq(json, File.ReadAllText(user.CollectionsPath), "file untouched");
    Directory.Delete(root, true);
});

Test("Icons: Steam's GetApps answer gives icon hashes; only empty or tool-set icons are managed", () =>
{
    var hashes = SteamStore.IconHashes("""{"response":{"apps":[{"appid":384190,"name":"ABZU","icon":"0a1b2c3d"},{"appid":5,"icon":""},{"appid":6,"icon":"../x"}]}}""").ToList();
    Eq("384190:0a1b2c3d", string.Join(",", hashes.Select(h => $"{h.AppId}:{h.Hash}")));
    Eq(0, SteamStore.IconHashes("not json").Count());
    var grid = Path.Combine(Path.GetTempPath(), "grid");
    var e = ShortcutsFile.NewEntry("ABZU", "x.exe", "", "", icon: "", lastPlayTime: 0);
    True(Sync.IsOurIcon(grid, e), "no icon");
    ShortcutsFile.SetIcon(e, Path.Combine(grid, "123_icon.jpg"));
    True(Sync.IsOurIcon(grid, e), "icon the tool set");
    ShortcutsFile.SetIcon(e, @"C:\Games\ABZU\AbzuGame.exe");
    True(!Sync.IsOurIcon(grid, e), "your own icon is kept");
});

Test("Setup check: ready launchers pass, a missing one is installed on yes, sign-in is offered, a no skips it", () =>
{
    var states = new Dictionary<GameSource, LauncherState>
    {
        [GameSource.Epic] = LauncherState.Missing, [GameSource.Ubisoft] = LauncherState.Ready, [GameSource.EA] = LauncherState.NoLibrary,
        [GameSource.Gog] = LauncherState.Ready,
    };
    var installed = new List<string>(); var opened = new List<GameSource>();
    bool Install(LauncherNeeds n) { installed.Add(n.WingetId); states[n.Source] = LauncherState.NoLibrary; return true; }
    void Open(GameSource g) { opened.Add(g); if (g == GameSource.Epic) states[g] = LauncherState.Ready; }
    var output = new StringWriter();
    // Epic: yes install, yes open (then Enter); EA: no to opening.
    var ready = Setup.Ensure(SyncOptions.AllSources, g => states[g], Install, Open, new StringReader("\ny\n\nn\n"), output);
    Eq("HeroicGamesLauncher.HeroicGamesLauncher", string.Join(",", installed));
    Eq("Epic", string.Join(",", opened));
    True(ready.SetEquals(SyncOptions.AllSources), "Epic set up; Ubisoft ready; EA kept (its installed games are still found)");
    True(output.ToString().Contains("[OK] Ubisoft Connect: ready"), output.ToString());
    True(output.ToString().Contains("Close Heroic"), "sign-in steps shown");

    states[GameSource.Epic] = LauncherState.Missing;
    var skipped = Setup.Ensure(new HashSet<GameSource> { GameSource.Epic }, g => states[g], _ => throw new Exception("not asked"), _ => { },
        new StringReader("n\n"), new StringWriter());
    Eq(0, skipped.Count, "no to installing: Epic skipped this time");

    var report = new StringWriter();
    var noAsk = Setup.Ensure(SyncOptions.AllSources, g => g == GameSource.EA ? LauncherState.NoLibrary : LauncherState.Missing,
        _ => throw new Exception("never installs without asking"), _ => throw new Exception("never opens without asking"), null, report);
    Eq("EA", string.Join(",", noAsk), "without a console: only reports; EA's installed games still synced");
    True(report.ToString().Contains("Heroic Games Launcher: not installed"), report.ToString());
    True(report.ToString().Contains("Heroic Games Launcher (GOG): not installed. It's needed for your GOG games"), report.ToString());
});

Test("Setup check: Heroic serves Epic and GOG: installed once, a no skips both, GOG sign-in offered on its own", () =>
{
    var heroicState = LauncherState.Missing;
    bool gogSignedIn = false;
    LauncherState Check(GameSource g) => heroicState == LauncherState.Missing ? LauncherState.Missing
        : g == GameSource.Gog ? (gogSignedIn ? LauncherState.Ready : LauncherState.NoLibrary) : LauncherState.Ready;
    var epicAndGog = new HashSet<GameSource> { GameSource.Epic, GameSource.Gog };

    int asked = 0;
    var output = new StringWriter();
    var none = Setup.Ensure(epicAndGog, Check, _ => { asked++; return true; }, _ => { }, new StringReader("n\n"), output);
    Eq(0, none.Count, "no to installing Heroic: Epic and GOG skipped");
    Eq(0, asked, "nothing installed");
    Eq(1, System.Text.RegularExpressions.Regex.Matches(output.ToString(), "Install Heroic Games Launcher now\\?").Count, "asked once, not again for GOG");

    var opened = new List<GameSource>();
    output = new StringWriter();
    // yes to installing (for Epic, then ready), yes to opening Heroic for GOG, Enter when signed in
    var ready = Setup.Ensure(epicAndGog, Check, _ => { heroicState = LauncherState.Ready; return true; },
        g => { opened.Add(g); gogSignedIn = true; }, new StringReader("y\ny\n\n"), output);
    True(ready.SetEquals(epicAndGog), string.Join(",", ready));
    Eq("Gog", string.Join(",", opened));
    True(output.ToString().Contains("Heroic Games Launcher (GOG): installed, but not signed in to GOG yet"), output.ToString());
    True(output.ToString().Contains("Open Heroic Games Launcher so you can sign in to GOG?"), output.ToString());
    True(output.ToString().Contains("then \"GOG\""), "GOG sign-in steps shown");

    gogSignedIn = false;
    var report = Setup.Ensure(epicAndGog, Check, _ => throw new Exception("no"), _ => throw new Exception("no"), null, new StringWriter());
    Eq("Epic", string.Join(",", report), "without a console: GOG without a library has nothing to sync");
});

Test("Setup check: the program of a registered link type", () =>
{
    Eq(@"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop\EALaunchHelper.exe", Setup.ExeOf("\"C:\\Program Files\\Electronic Arts\\EA Desktop\\EA Desktop\\EALaunchHelper.exe\" \"%1\""));
    Eq(@"C:\Ubisoft\upc.exe", Setup.ExeOf(@"C:\Ubisoft\upc.exe %1"));
    Eq(null, Setup.ExeOf("rundll32"));
});

Test("Collections: an extra collection from an older version is removed the way Steam records deletions", () =>
{
    var c = Collections.Parse(File.ReadAllText(Fixture("collections.json")), 1)!;
    c.SetOwnCollection("Epic Games - Installed", new uint[] { 5u });
    var c2 = Collections.Parse(c.ToJson(), 2)!;
    c2.DeleteOwnCollection("Epic Games - Installed");
    var entry = CollectionEntry(c2.ToJson(), "user-collections.heroicsync-" + Collections.KeyFor("Epic Games - Installed")["heroicsync-".Length..]);
    True(entry.GetProperty("is_deleted").GetBoolean(), "marked deleted");
    True(!entry.TryGetProperty("value", out _), "no game list left");
    var c3 = Collections.Parse(c2.ToJson(), 3)!;
    c3.DeleteOwnCollection("Epic Games - Installed");
    c3.DeleteOwnCollection("Never existed");
    True(!c3.Changed, "deleting twice or deleting nothing changes nothing");
});

// ---------- 0.6: apps, Ubisoft Connect / EA app, the menu, one copy per game ----------
const string ValhallaDir = @"D:\Ubisoft\Ubisoft Game Laucher\games\Assassin's Creed Valhalla";
LibraryGame Ubi(string id, string title, string? dir = null) =>
    new(GameSource.Ubisoft, id, title, true, dir, LibraryGame.UbisoftUrl(id));
LibraryGame Ea(string ids, string title) => new(GameSource.EA, ids, title, true, @"C:\EA Games\" + title, LibraryGame.EaUrl(ids));

Test("Epic metadata: Discord is an app (software, no games category); games and Ubisoft game ids are read", () =>
{
    // Category lists as in real Legendary metadata (Discord, a normal game, Skull and Bones).
    var discord = EpicMetadata.Parse("""{"app_name":"6fbbc765b38c4f2ea3d9a9caa620bae7","metadata":{"categories":[{"path":"applications"},{"path":"public"},{"path":"software"}],"customAttributes":{"FolderName":{"type":"STRING","value":"Discord"}}}}""")!;
    True(discord.IsApp, "Discord is an app");
    var game = EpicMetadata.Parse("""{"metadata":{"categories":[{"path":"applications"},{"path":"games"}]}}""")!;
    True(!game.IsApp, "game");
    var skull = EpicMetadata.Parse("""{"metadata":{"categories":[{"path":"games"},{"path":"applications"}],"customAttributes":{"GameID":{"type":"STRING","value":"1713"},"ThirdPartyManagedProvider":{"type":"STRING","value":"UbisoftConnect"}}}}""")!;
    Eq("1713", skull.UbisoftGameId);
    True(!EpicMetadata.Parse("""{"metadata":{}}""")!.IsApp, "no categories: treated as a game");
    Eq(null, EpicMetadata.Parse("not json"));
});

Test("Apps are left out, and an app the old version added (Discord) is removed", () =>
{
    var raw = HeroicInstall.ParseLibrary(HeroicLibraryJson(("discord", "Discord", false, false, null), ("hades", "Hades", true, false, null)));
    var lib = EpicLibrary.FromHeroic(raw, null, a => a == "discord" ? new EpicMetadata(new[] { "applications", "public", "software" }, null) : null, _ => null);
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    var plan = Sync.Plan(lib, sf, new SyncOptions(), selfTarget);
    Eq("Hades", string.Join(",", plan.ToAdd.Select(g => g.Title)));
    True(plan.Skipped.Any(s => s.Game.Title == "Discord" && s.Reason.StartsWith("an app")), "Discord skipped as an app");

    sf.Add(ShortcutsFile.NewEntry("Discord", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor("discord"), "", 0));
    plan = Sync.Plan(lib, sf, new SyncOptions(), selfTarget);
    Eq("Discord", string.Join(",", plan.ToRemove.Select(r => r.Entry.GetString("AppName"))), "synced app removed");
    Eq("Discord,Hades", string.Join(",", Sync.Plan(lib, sf, new SyncOptions { IncludeApps = true }, selfTarget).Existing.Select(x => x.Game.Title).Concat(
        Sync.Plan(lib, sf, new SyncOptions { IncludeApps = true }, selfTarget).ToAdd.Select(g => g.Title))), "--include-apps keeps it");
});

Test("Shortcut identity: Epic, Ubisoft Connect and EA app links made by the tool; BoilR's Ubisoft shortcut is not ours", () =>
{
    Eq("epic:Curry", ManagedShortcut.IdOf(selfTarget.LaunchOptionsFor("Curry")));
    Eq("epic:Curry", ManagedShortcut.IdOf(HeroicInstall.LaunchOptionsFor("Curry")), "Heroic's own shortcut");
    Eq("ubisoft:13", ManagedShortcut.IdOf(selfTarget.LaunchOptionsForUrl(LibraryGame.UbisoftUrl("13"))));
    Eq("ubisoft:13", ManagedShortcut.IdOf("\"C:\\t\\SteamLibraryHub.dll\" play \"uplay://launch/13/0\""), "dotnet + dll form");
    Eq("ea:1015365,1035052", ManagedShortcut.IdOf(selfTarget.LaunchOptionsForUrl(LibraryGame.EaUrl("1015365,1035052"))));
    Eq(null, ManagedShortcut.IdOf("\"uplay://launch/13/0\""), "BoilR's");
    True(ManagedShortcut.IsOtherUbisoftShortcutFor("\"C:\\Ubisoft\\upc.exe\"", "\"uplay://launch/13/0\"", "13"), "BoilR's Ubisoft shortcut recognised");
    True(!ManagedShortcut.IsOtherUbisoftShortcutFor("\"C:\\Ubisoft\\upc.exe\"", "\"uplay://launch/135/0\"", "13"), "other id");
});

Test("Ubisoft Connect: the user's own Valhalla shortcut (to the game folder) counts as already in Steam", () =>
{
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf")); // a hand-made Valhalla shortcut, as Steam wrote it
    var lib = new List<LibraryGame> { Ubi("13504", "Assassin's Creed Valhalla", ValhallaDir), Ubi("4", "Far Cry 3", @"D:\Ubisoft\games\Far Cry 3") };
    var plan = Sync.Plan(lib, sf, new SyncOptions(), selfTarget);
    Eq("Far Cry 3", string.Join(",", plan.ToAdd.Select(g => g.Title)));
    True(plan.Skipped.Single().Reason.Contains("already in Steam as \"Assassins Creed: Valhalla\""), plan.Skipped.Single().Reason);
    Eq("play \"uplay://launch/4/0\"", selfTarget.LaunchOptionsForUrl(plan.ToAdd[0].LaunchUrl));
    Eq(0, Sync.Plan(lib, sf, new SyncOptions { Sources = new HashSet<GameSource> { GameSource.Epic } }, selfTarget).ToAdd.Count, "Ubisoft not picked: nothing");
    True(Sync.IsInside("\"D:\\Ubisoft\\Ubisoft Game Laucher\\games\\Assassin's Creed Valhalla\\ACValhalla.exe\"", ValhallaDir + "\\"), "inside");
    True(!Sync.IsInside(@"D:\Ubisoft\games\Far Cry 3 Blood Dragon\x.exe", @"D:\Ubisoft\games\Far Cry 3"), "sibling folder is not inside");
});

Test("Every copy: the same game from two launchers gets two shortcuts, the second named with its store", () =>
{
    var sf = ShortcutsFile.CreateEmpty();
    var lib = Lib(HeroicInstall.ParseLibrary(HeroicLibraryJson(("Kinglet", "Far Cry® 3", false, false, null))))
        .Append(Ubi("4", "Far Cry 3")).Append(Ea("71715", "Mass Effect")).ToList();
    var plan = Sync.Plan(lib, sf, new SyncOptions(), selfTarget);
    Eq(3, plan.ToAdd.Count);
    Eq("Far Cry® 3", plan.NameOf(plan.ToAdd.Single(g => g.FromEpic)));
    Eq("Far Cry 3 (Ubisoft Connect)", plan.NameOf(plan.ToAdd.Single(g => g.Source == GameSource.Ubisoft)));
    Eq("Mass Effect", plan.NameOf(plan.ToAdd.Single(g => g.Source == GameSource.EA)));
    foreach (var g in plan.ToAdd) sf.Add(ShortcutsFile.NewEntry(plan.NameOf(g), selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(g.LaunchUrl), "", 0));
    Eq(3, sf.Entries.Select(ShortcutsFile.ShortIdOf).Distinct().Count(), "three different Steam ids");
    var again = Sync.Plan(lib, sf, new SyncOptions(), selfTarget);
    Eq(0, again.ToAdd.Count + again.ToUpdate.Count + again.ToRemove.Count, "second run: nothing to do");
});

Test("One copy: games you have on Steam are left out (and removed if synced before); one copy across launchers", () =>
{
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf")); // contains the hand-made Valhalla shortcut
    var epic = Lib(HeroicInstall.ParseLibrary(HeroicLibraryJson(
        ("Curry", "ABZU", false, false, null), ("Kinglet", "Far Cry 3", false, false, null),
        ("Avocado", "Assassin's Creed® Valhalla", false, false, null), ("Owned", "Hades", true, false, null))));
    sf.Add(ShortcutsFile.NewEntry("Hades", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor("Owned"), "", 0));
    var lib = epic.Append(Ubi("4", "Far Cry 3", @"D:\Ubisoft\games\Far Cry 3")).Append(Ubi("13504", "Assassin's Creed Valhalla", ValhallaDir)).ToList();
    var steamIds = new Dictionary<string, uint> { ["epic:Curry"] = 384190, ["epic:Owned"] = 1145360, ["epic:Kinglet"] = 220240, ["ubisoft:4"] = 220240 };
    var owned = new HashSet<uint> { 384190, 1145360 };

    var plan = Sync.Plan(lib, sf, new SyncOptions { OneCopy = true }, selfTarget, steamIds, owned);
    Eq("Far Cry 3", string.Join(",", plan.ToAdd.Select(g => g.Title)));
    Eq(GameSource.Ubisoft, plan.ToAdd[0].Source, "installed copy wins over the not-installed Epic one");
    string Why(string title, string store) => plan.Skipped.Single(s => s.Game.Title == title && s.Game.StoreLabel == store).Reason;
    Eq("you have it on Steam", Why("ABZU", "Epic Games"));
    Eq("you also have it from Ubisoft Connect", Why("Far Cry 3", "Epic Games"));
    True(Why("Assassin's Creed® Valhalla", "Epic Games").Contains("already in Steam as \"Assassins Creed: Valhalla\""), "hand-made shortcut wins");
    Eq("Hades (you have it on Steam)", string.Join(",", plan.ToRemove.Select(r => $"{r.Entry.GetString("AppName")} ({r.Reason})")), "synced before, now removed");

    var every = Sync.Plan(lib, sf, new SyncOptions { OneCopy = false }, selfTarget, steamIds, owned);
    Eq(0, every.ToRemove.Count, "every copy: nothing removed");
    Eq(4, every.ToAdd.Count, "every copy: ABZU, both Far Cry 3, Epic Valhalla");
});

Test("Menu: numbers typed in the console", () =>
{
    string S(HashSet<GameSource>? s) => s is null ? "invalid" : string.Join("+", s.OrderBy(x => x));
    Eq("Epic+Ubisoft", S(Menu.ParseSources("1 3")));
    Eq("Epic+Ubisoft", S(Menu.ParseSources("1,3")));
    Eq("Epic+Ubisoft", S(Menu.ParseSources("13")));
    Eq("EA", S(Menu.ParseSources("2")));
    Eq("Gog", S(Menu.ParseSources("4")));
    Eq("Epic+Gog", S(Menu.ParseSources("3 4")));
    Eq("Epic+Ubisoft+EA+Gog", S(Menu.ParseSources("5")));
    Eq("invalid", S(Menu.ParseSources("6")));
    Eq("invalid", S(Menu.ParseSources("epic")));
    Eq("Epic+EA", S(Menu.ParseSourceList("epic,ea")));
    Eq("Epic+Ubisoft+EA+Gog", S(Menu.ParseSourceList("all")));
    Eq("Epic+Gog", S(Menu.ParseSourceList("gog,epic")));
    Eq("invalid", S(Menu.ParseSourceList("steam")));

    var current = new HashSet<GameSource> { GameSource.Epic };
    var output = new StringWriter();
    Eq("Epic", S(Menu.AskSources(current, new StringReader("\n"), output)), "Enter keeps the last choice");
    True(output.ToString().Contains("1. Ubisoft Connect games") && output.ToString().Contains("4. GOG games (through Heroic)") &&
         output.ToString().Contains("5. All of them") && output.ToString().Contains("[3]"), output.ToString());
    var all = new StringWriter();
    Menu.AskSources(new HashSet<GameSource>(SyncOptions.AllSources), new StringReader("\n"), all);
    True(all.ToString().Contains("[5]"), all.ToString());
    Eq("EA", S(Menu.AskSources(current, new StringReader("9\n2\n"), new StringWriter())), "wrong answer: asked again");
    Eq("Epic", S(Menu.AskSources(current, new StringReader(""), new StringWriter())), "no input (closed console): last choice");
    True(Menu.AskOneCopy(false, new StringReader("1\n"), new StringWriter()), "1 = one copy");
    True(!Menu.AskOneCopy(true, new StringReader("2\n"), new StringWriter()), "2 = every copy");
    True(Menu.AskOneCopy(true, new StringReader("\n"), new StringWriter()), "Enter keeps");
});

Test("Settings: menu choices and the API key are remembered", () =>
{
    var dir = Directory.CreateTempSubdirectory("hss-").FullName;
    var fresh = Settings.Load(dir);
    True(fresh.Sources.SetEquals(SyncOptions.AllSources) && !fresh.OneCopy, "defaults: all launchers, every copy");
    new Settings { Sources = new HashSet<GameSource> { GameSource.Ubisoft, GameSource.Epic }, OneCopy = true, SteamApiKey = "ABC" }.Save(dir);
    var back = Settings.Load(dir);
    True(back.Sources.SetEquals(new[] { GameSource.Ubisoft, GameSource.Epic }), "sources");
    True(back.OneCopy, "one copy");
    Eq("ABC", back.SteamApiKey);

    // "All of them" stays all of them when GOG arrives: a file from 0.8 listed the three launchers of the time
    File.WriteAllText(Path.Combine(dir, "settings.json"), """{"sources":["ubisoft","ea","epic"],"oneCopy":false}""");
    True(Settings.Load(dir).Sources.SetEquals(SyncOptions.AllSources), "0.8's all = all, GOG included");
    new Settings { Sources = new HashSet<GameSource> { GameSource.Ubisoft, GameSource.EA, GameSource.Epic } }.Save(dir);
    True(!Settings.Load(dir).Sources.Contains(GameSource.Gog), "the same three picked by hand in 0.9 stay three");
    new Settings { Sources = new HashSet<GameSource>(SyncOptions.AllSources) }.Save(dir);
    True(File.ReadAllText(Path.Combine(dir, "settings.json")).Contains("\"all\": true"), "all remembered as all");
    True(Settings.Load(dir).Sources.SetEquals(SyncOptions.AllSources), "all");
});

Test("Steam games you have: localconfig.vdf, library folders, Web API", () =>
{
    var localConfig = """
        "UserLocalConfigStore"
        {
            "friends" { "123" { "name" "x" } }
            "Software"
            {
                "Valve"
                {
                    "Steam"
                    {
                        "apps"
                        {
                            "220240" { "LastPlayed" "1" "cloud" { "last_sync_state" "synchronized" } }
                            "3593710184" { "LastPlayed" "2" }
                            "-701257112" { }
                            "1145360" { "autocloud" { "lastlaunch" "1" } }
                        }
                    }
                }
            }
            "apptickets" { "999" "abc" }
        }
        """;
    Eq("220240,1145360", string.Join(",", SteamOwnership.FromLocalConfig(localConfig)), "only real app ids under apps");
    var folders = """
        "libraryfolders"
        {
            "0" { "path" "C:\\Program Files (x86)\\Steam" "apps" { "228980" "1234" "70" "5" } }
            "1" { "path" "D:\\SteamLibrary" "apps" { "384190" "99" } }
        }
        """;
    Eq("228980,70,384190", string.Join(",", SteamOwnership.FromLibraryFolders(folders)));
    Eq("10,20", string.Join(",", SteamOwnership.FromWebApi("""{"response":{"game_count":2,"games":[{"appid":10,"playtime_forever":0},{"appid":20}]}}""")!));
    Eq(null, SteamOwnership.FromWebApi("""{"response":{}}"""), "private profile / bad key: no list");
});

Test("EA app: installerdata.xml (both layouts) and the download folder setting", () =>
{
    var newer = """
        <?xml version="1.0" encoding="UTF-8"?>
        <DiPManifest version="4.0">
          <contentIDs><contentID>1015365</contentID><contentID>1015366</contentID></contentIDs>
          <gameTitles><gameTitle locale="de_DE">Spiel</gameTitle><gameTitle locale="en_US">Battlefield™ 1</gameTitle></gameTitles>
        </DiPManifest>
        """;
    var info = EaLibrary.ParseInstallerData(newer, "Battlefield 1")!.Value;
    Eq("Battlefield™ 1", info.Title);
    Eq("1015365,1015366", string.Join(",", info.ContentIds));
    var older = """<game manifestVersion="1.1"><metadata><localeInfo locale="en_US"><title>Mass Effect 2</title></localeInfo></metadata><contentIDs><contentID>71715</contentID></contentIDs></game>""";
    Eq("Mass Effect 2", EaLibrary.ParseInstallerData(older, "x")!.Value.Title);
    Eq("Folder Name", EaLibrary.ParseInstallerData("<a><contentIDs><contentID>1</contentID></contentIDs></a>", "Folder Name")!.Value.Title);
    Eq(null, EaLibrary.ParseInstallerData("<a/>", "x"), "no content id: not a game");
    Eq("D:\\EA Games\\", string.Join("|", EaLibrary.DownloadDirsFromIni("user.locale=en_US\r\nuser.downloadinplacedir=D:\\EA Games\\\r\n")));
    Eq("E:\\EA\\", string.Join("|", EaLibrary.DownloadDirsFromIni("machine.bgsstartaction=0\r\nmachine.downloadinplacedir=E:\\EA\\\r\n")), "machine.ini");
    Eq(@"D:\Ubisoft\games\Assassin's Creed Valhalla", Path.DirectorySeparatorChar == '\\' ? UbisoftLibrary.NormalizeDir("D:/Ubisoft/games/Assassin's Creed Valhalla/") : @"D:\Ubisoft\games\Assassin's Creed Valhalla");
});

TestAsync("End to end with Ubisoft Connect: added through the tool, not in the Epic collection; old Discord shortcut removed", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    File.Copy(Fixture("collections_synced.json"), user.CollectionsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(
        ("Curry", "ABZU", false, false, null), ("discord", "Discord", false, false, null)));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    var heroic = HeroicInstall.Locate(exe, heroicData);
    Directory.CreateDirectory(Path.GetDirectoryName(heroic.MetadataPath("discord"))!);
    File.WriteAllText(heroic.MetadataPath("discord"), """{"metadata":{"categories":[{"path":"applications"},{"path":"public"},{"path":"software"}]}}""");
    { // the 0.5 sync had added Discord
        var sf0 = ShortcutsFile.Load(user.ShortcutsPath);
        sf0.Add(ShortcutsFile.NewEntry("Discord", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor("discord"), "", 0));
        File.WriteAllBytes(user.ShortcutsPath, sf0.Serialize());
    }
    var opts = new SyncOptions
    {
        Artwork = false, StoreNotes = false, Target = selfTarget, StateDir = Path.Combine(root, "state"), SteamRunning = () => false, BackupRoot = Path.Combine(root, "b"),
        ScanLaunchers = (sources, _) => sources.Contains(GameSource.Ubisoft) ? new List<LibraryGame> { Ubi("4", "Far Cry 3", @"D:\Ubisoft\games\Far Cry 3"), Ubi("13504", "Assassin's Creed Valhalla", ValhallaDir) } : new(),
    };
    var steam = new SteamInstall(Path.Combine(root, "Steam"));
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    var sf = ShortcutsFile.Load(user.ShortcutsPath);
    Eq("ABZU,Assassins Creed: Valhalla,Far Cry 3", string.Join(",", sf.Entries.Select(e => e.GetString("AppName")).OrderBy(x => x)), "Discord gone, Valhalla not doubled");
    var farCry = sf.Entries.Single(e => e.GetString("AppName") == "Far Cry 3");
    Eq("play \"uplay://launch/4/0\"", farCry.GetString("LaunchOptions"));
    Eq(selfTarget.Exe, farCry.GetString("Exe"));
    var epicCollection = JsonDocument.Parse(CollectionValue(File.ReadAllText(user.CollectionsPath), "Epic Games")).RootElement.GetProperty("added")
        .EnumerateArray().Select(x => x.GetUInt32()).ToList();
    True(epicCollection.Contains(ShortcutsFile.ShortIdOf(sf.Entries.Single(e => e.GetString("AppName") == "ABZU"))), "ABZU in Epic Games");
    True(!epicCollection.Contains(ShortcutsFile.ShortIdOf(farCry)), "Far Cry 3 (Ubisoft Connect) not in Epic Games");

    var before = File.ReadAllBytes(user.ShortcutsPath);
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    True(before.SequenceEqual(File.ReadAllBytes(user.ShortcutsPath)), "second run changes nothing");
});

// ---------- 0.7: owned but not installed Ubisoft Connect / EA app games, and their collections ----------
byte[] Varint(ulong v) { var l = new List<byte>(); while (v >= 0x80) { l.Add((byte)(v | 0x80)); v >>= 7; } l.Add((byte)v); return l.ToArray(); }
byte[] PbNumber(int field, ulong v) => Varint((ulong)field << 3).Concat(Varint(v)).ToArray();
byte[] PbBytes(int field, byte[] d) => Varint((ulong)field << 3 | 2).Concat(Varint((ulong)d.Length)).Concat(d).ToArray();
byte[] UbiProduct(uint id, uint installId, string yaml) =>
    PbBytes(1, PbNumber(1, id).Concat(PbNumber(2, installId)).Concat(PbBytes(3, Encoding.UTF8.GetBytes(yaml))).ToArray());

Test("Ubisoft Connect library: owned games only; DLC, unlocks, Steam copies and products you don't own are left out", () =>
{
    var configurations = new[]
    {
        UbiProduct(54, 540, "version: 2.0\nroot:\n  name: l1\n  hidden: yes\n  thumb_image: cover.jpg\n  start_game:\n    online:\n      overlay: yes\nlocalizations:\n  default:\n    l1: Assassin's Creed® III\n  zh-CN:\n    l1: 刺客信条 3\n"),
        UbiProduct(111, 0, "root:\n  name: 'Prince of Persia: It''s Time'\n  thumb_image: l2\n  start_game:\n    online:\n"),
        UbiProduct(112, 0, "root:\r\n  name: \"Far Cry: \\u0033\"\r\n  start_game:\r\n    online:\r\n"),
        UbiProduct(438, 0, "root:\n  name: \"An Unlock\"\n  is_ulc: yes\n  start_game:\n"),
        UbiProduct(515, 515, "root:\n  name: \"A DLC\"\n"),
        UbiProduct(661, 661, "root:\n  name: Steam Game\n  start_game:\n    steam:\n  third_party_platform:\n    name: Steam\n"),
        UbiProduct(413, 413, "root:\n  name: The Crew\n  start_game:\n    online:\n"),
        UbiProduct(1083, 0, ""),
    }.SelectMany(x => x).ToArray();
    var ownership = new uint[] { 54, 111, 112, 438, 515, 661, 1083 }.SelectMany(id => PbBytes(1, PbNumber(1, id).Concat(PbNumber(2, id)).ToArray())).ToArray();

    // The same encrypted envelope Ubisoft Connect writes.
    var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
    byte[] Seal(byte[] plain)
    {
        byte[] nonce = new byte[12], tag = new byte[16], cipher = new byte[plain.Length];
        using (var aes = new System.Security.Cryptography.AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        var crypto = PbNumber(1, 1).Concat(PbBytes(2, Encoding.ASCII.GetBytes("abc123"))).Concat(PbBytes(3, nonce)).Concat(PbBytes(4, tag)).ToArray();
        return PbBytes(1, PbBytes(1, PbNumber(1, 1).Concat(PbBytes(2, crypto)).ToArray()).Concat(PbBytes(2, cipher)).ToArray());
    }
    byte[] KeyById(string id) { Eq("abc123", id); return key; }
    var games = UbisoftCache.Games(UbisoftCache.Decrypt(Seal(configurations), KeyById), UbisoftCache.OwnedIds(UbisoftCache.Decrypt(Seal(ownership), KeyById)));
    Eq("54:540:Assassin's Creed® III|111:0:Prince of Persia: It's Time|112:0:Far Cry: 3", string.Join("|", games.Select(g => $"{g.Id}:{g.InstallId}:{g.Title}")));
    True(games[0].CoverUrl!.EndsWith("/cover.jpg") && games[1].CoverUrl is null, "cover only when it is an image file");

    foreach (var bad in new[] { Array.Empty<byte>(), new byte[] { 0x0a, 0x7f, 1 }, PbBytes(1, PbNumber(1, 2)) })
    {
        bool refused = false;
        try { UbisoftCache.Decrypt(bad, KeyById); } catch (InvalidDataException) { refused = true; }
        True(refused, "unknown format is reported, not crashed on");
    }
});

Test("Ubisoft Connect: owned and installed games are merged; a 0.6 shortcut under the install id is kept", () =>
{
    var owned = new List<UbisoftProduct> { new(54, 540, "Assassin's Creed III", null), new(4, 4, "Far Cry 3", null) };
    var merged = UbisoftLibrary.Merge(owned, new() { Ubi("540", "AC3", @"D:\u\ac3"), Ubi("99", "Free Game", @"D:\u\free") });
    Eq("54:True,4:False,99:True", string.Join(",", merged.Select(g => $"{g.Key}:{g.IsInstalled}")));
    Eq("ubisoft:540", merged[0].FormerId);
    var sf = ShortcutsFile.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
    sf.Add(ShortcutsFile.NewEntry("AC3", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(LibraryGame.UbisoftUrl("540")), "", 0));
    var plan = Sync.Plan(merged, sf, new SyncOptions { Prune = true }, selfTarget);
    Eq("Far Cry 3,Free Game", string.Join(",", plan.ToAdd.Select(g => g.Title)));
    Eq(1, plan.ToUpdate.Count, "old shortcut updated, not doubled");
    Eq(0, plan.ToRemove.Count, "and not pruned");
});

const string EaLog = """
       80	[2026-12-16T11:40:09.309Z]	PID:  1404	TID:  1212	INFO    	(eax::components::launchCheck::LaunchCheckComponent::Impl::requestLicenseRefresh)	Skipping license request because no launch entitlement was found for offerId=[OFB-EAST:1]
       81	[2026-12-16T11:40:09.309Z]	PID:  1404	TID:  1212	VERBOSE 	(eax::ui::GamesManagerProxy::getGameStatusV2)	offerId=[OFB-EAST:1] slug=[battlefield-4]
       82	[2026-12-16T11:40:09.309Z]	PID:  1404	TID:  1212	VERBOSE 	(eax::ui::GamesManagerProxy::getGameStatusV2)	offerId=[Origin.OFR.50.2] slug=[battlefield-4]
       83	[2026-12-16T11:40:09.309Z]	PID:  1404	TID:  1212	VERBOSE 	(eax::ui::GamesManagerProxy::getGameStatusV2)	offerId=[DR:3] slug=[some-dlc]
       84	[2026-12-16T11:40:09.309Z]	PID:  1404	TID:  1212	VERBOSE 	(eax::ui::GamesManagerProxy::getGameStatusV2)	offerId=[DR:4] slug=[only-viewed]
       85	[2026-12-16T11:40:09.309Z]	PID:  1404	TID:  1212	VERBOSE 	(eax::ui::GamesManagerProxy::getGameStatusV2)	Found no offer id matching 'DR:4' in entitlement list
    """;
const string EaCatalog = """
    {"data":{"legacyOffers":[{"offerId":"OFB-EAST:1","contentId":"1007968"},{"offerId":"Origin.OFR.50.2","contentId":"1007077"},null,{"offerId":"DR:3","contentId":""}],
     "gameProducts":{"items":[
      {"originOfferId":"OFB-EAST:1","gameSlug":"battlefield-4","baseItem":{"title":"Battlefield 4\n","gameType":"BASE_GAME","packArt":{"largestImage":{"path":"https://x/p.jpg"}},"keyArt":null}},
      {"originOfferId":"Origin.OFR.50.2","gameSlug":"battlefield-4","baseItem":{"title":"Battlefield 4","gameType":"BASE_GAME","packArt":null,"keyArt":null}},
      {"originOfferId":"DR:3","gameSlug":"some-dlc","baseItem":{"title":"Some DLC","gameType":"MICRO_CONTENT"}},null]}}}
    """;

Test("EA app library: offers from its log, titles from the catalog, remembered per account", () =>
{
    Eq("DR:3,OFB-EAST:1,Origin.OFR.50.2", string.Join(",", EaOwned.OffersInLog(EaLog).Order(StringComparer.Ordinal)), "viewed in the store but not owned: left out");

    var state = Directory.CreateTempSubdirectory("hss-").FullName;
    int calls = 0;
    string? answer = null;
    Task<string?> Web(string url, CancellationToken ct) { calls++; True(Uri.UnescapeDataString(url).Contains("\"OFB-EAST:1\""), url); return Task.FromResult(answer); }
    var ea = new EaOwned(state);
    Eq(null, ea.Read("user_1", EaLog, Web), "catalog unreachable: unknown, nothing remembered");
    answer = """{"data":null,"errors":[{"message":"Graphql validation error"}]}""";
    Eq(null, ea.Read("user_1", EaLog, Web), "catalog changed: unknown");
    answer = EaCatalog;
    var games = ea.Read("user_1", EaLog, Web)!;
    Eq("Battlefield 4", games.Single()[0].Title, "one game for two editions; the DLC is not a game");
    Eq("OFB-EAST:1", games.Single()[0].OfferId);
    Eq(3, calls);
    Eq(1, ea.Read("user_1", "", Web)!.Count, "log started over: still known");
    Eq(1, ea.Read("user_1", EaLog, Web)!.Count);
    Eq(3, calls, "known offers are not looked up again");
    Eq(null, ea.Read("user_2", "", Web), "another account has its own library");
    Eq("1007077,1007968", string.Join(",", ea.ContentIdsOf("OFB-EAST:1").Order()), "to find the installed game's folder from its shortcut");

    var installed = new LibraryGame(GameSource.EA, "1007968,1007969", "Battlefield 4™", true, @"D:\EA Games\BF4", LibraryGame.EaUrl("1007968,1007969"));
    var merged = EaLibrary.Merge(games, new() { installed }).Single();
    // The EA app reads the link's ids as content ids: an offer id there made it show "Removed games" (0.7-0.8).
    Eq("ea:1007968,1007077", merged.Id, "content ids of the game's base offers");
    Eq("origin2://game/launch?offerIds=1007968,1007077&autoDownload=1", merged.LaunchUrl);
    Eq("ea:OFB-EAST:1,ea:1007968,1007969", string.Join(",", merged.FormerIds), "shortcuts made by 0.7-0.8 (offer id) and 0.6 (installed ids)");
    True(merged.IsInstalled && merged.InstallDir == @"D:\EA Games\BF4", "installed");
    Eq("ea:1007968,1007077", ManagedShortcut.IdOf(selfTarget.LaunchOptionsForUrl(merged.LaunchUrl)), "recognised on the next sync");
    Eq("1007968,1007077", EaLibrary.ContentIdsForLink("OFB-EAST:1", ea), "a 0.8 shortcut's offer id is turned into content ids when played");
    Eq(null, EaLibrary.ContentIdsForLink("UNKNOWN:1", ea));

    var sf = ShortcutsFile.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
    sf.Add(ShortcutsFile.NewEntry("Battlefield 4", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(LibraryGame.EaUrl("OFB-EAST:1")), "", 0));
    var plan = Sync.Plan(new[] { merged }, sf, new SyncOptions(), selfTarget);
    Eq(0, plan.ToAdd.Count, "the 0.8 shortcut is reused, not doubled");
    Eq(1, plan.ToUpdate.Count, "and updated to the content-id link");
});

Test("Prune: nothing is removed for a launcher whose library couldn't be read", () =>
{
    var sf = ShortcutsFile.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
    sf.Add(ShortcutsFile.NewEntry("Battlefield 4", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(LibraryGame.EaUrl("OFB-EAST:1")), "", 0));
    var none = new List<LibraryGame>();
    Eq(1, Sync.Plan(none, sf, new SyncOptions { Prune = true }, selfTarget).ToRemove.Count, "library read, game gone: removed");
    Eq(0, Sync.Plan(none, sf, new SyncOptions { Prune = true }, selfTarget, ownedUnknown: new HashSet<GameSource> { GameSource.EA }).ToRemove.Count, "library unknown: kept");
});

Test("Collections: your own \"EA\" collection is used and keeps its games; otherwise one is created; never an empty one", () =>
{
    var c = Collections.Parse(File.ReadAllText(Fixture("collections.json")), 1800000000)!;
    c.FillCollection("EA", Array.Empty<uint>());
    True(!c.Changed, "no empty collection");
    c.FillCollection("EA", new uint[] { 7u, 8u });
    True(CollectionValue(c.ToJson(), "EA").Contains("[7,8]"), "created");

    string mine = """[["user-collections.uc-mine",{"key":"user-collections.uc-mine","timestamp":1,"value":"{\"id\":\"uc-mine\",\"name\":\"ea\",\"added\":[5],\"removed\":[]}","version":"9"}]]""";
    var c2 = Collections.Parse(mine, 1800000000)!;
    c2.FillCollection("EA", new uint[] { 5u, 7u });
    True(CollectionValue(c2.ToJson(), "ea").Contains("\"added\":[5,7]"), "added to yours");
    Eq("", CollectionValue(c2.ToJson(), "EA"), "no second one");
    var c3 = Collections.Parse(c2.ToJson(), 1800000001)!;
    c3.FillCollection("EA", new uint[] { 7u });
    True(!c3.Changed, "nothing to add: untouched");
});

TestAsync("End to end: not-installed Ubisoft and EA games go to the \"Ubisoft\" and \"EA\" collections, with your own Valhalla shortcut", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    File.Copy(Fixture("collections_synced.json"), user.CollectionsPath);
    var lib = new List<LibraryGame>
    {
        Ubi("13504", "Assassin's Creed Valhalla", ValhallaDir),
        new(GameSource.Ubisoft, "46", "Far Cry 3", false, null, LibraryGame.UbisoftUrl("46")),
        new(GameSource.EA, "OFB-EAST:1", "Battlefield 4", false, null, LibraryGame.EaUrl("OFB-EAST:1")),
    };
    SyncOptions Options(params GameSource[] sources) => new()
    {
        Artwork = false, StoreNotes = false, Target = selfTarget, SteamRunning = () => false, Sources = sources.ToHashSet(),
        StateDir = Path.Combine(root, "state"), BackupRoot = Path.Combine(root, "b"),
        ScanLaunchers = (s, _) => lib.Where(g => s.Contains(g.Source)).ToList(),
    };
    string In(string collection)
    {
        var value = CollectionValue(File.ReadAllText(user.CollectionsPath), collection);
        if (value == "") return "(none)";
        var ids = JsonDocument.Parse(value).RootElement.GetProperty("added").EnumerateArray().Select(x => x.GetUInt32()).ToHashSet();
        return string.Join(",", ShortcutsFile.Load(user.ShortcutsPath).Entries.Where(e => ids.Contains(ShortcutsFile.ShortIdOf(e))).Select(e => e.GetString("AppName")).Order(StringComparer.Ordinal));
    }
    var steam = new SteamInstall(Path.Combine(root, "Steam"));
    Eq(0, await Sync.RunAsync(null, steam, user, Options(GameSource.Ubisoft, GameSource.EA)));
    Eq("Assassins Creed: Valhalla,Far Cry 3", In("Ubisoft"));
    Eq("Battlefield 4", In("EA"));
    Eq("(none)", In("Epic Games"), "no empty Epic Games collection when Epic has no games in Steam");

    var before = File.ReadAllText(user.CollectionsPath);
    Eq(0, await Sync.RunAsync(null, steam, user, Options(GameSource.Ubisoft, GameSource.EA)));
    Eq(before, File.ReadAllText(user.CollectionsPath), "second run changes nothing");
    Eq(0, await Sync.RunAsync(null, steam, user, Options(GameSource.EA)));
    Eq("Assassins Creed: Valhalla,Far Cry 3", In("Ubisoft"), "launcher not picked: its collection stays");
});

TestAsync("Images: an address without an image falls back to the launcher's cover, and is not asked again", async () =>
{
    var grid = Directory.CreateTempSubdirectory("hss-").FullName;
    var state = ArtworkState.Load(grid, "1");
    var web = new FakeImages("https://steam/header", "https://ea/tall");
    using var art = new Artwork(grid, state, handler: web);
    Task<ArtworkResult> Go() => art.RefreshAsync(7, "https://steam/tall", "https://steam/header", "https://steam/logo", CancellationToken.None, "https://steam/hero", "https://ea/tall");
    var r = await Go();
    Eq("4 written, 0 failed", $"{r.Written} written, {r.Failed} failed");
    Eq("https://ea/tall", state.Get("7p")!.Value.Source);
    Eq("https://steam/header", state.Get("7")!.Value.Source);
    Eq("https://steam/header", state.Get("7_hero")!.Value.Source, "no banner: the wide image");
    int asked = web.Asked;
    Eq(4, (await Go()).Unchanged);
    Eq(asked, web.Asked, "second run downloads nothing");
    web.Status = System.Net.HttpStatusCode.ServiceUnavailable;
    Eq(1, (await art.RefreshAsync(8, "https://steam/tall", null, null, CancellationToken.None, null, "https://ea/tall")).Failed, "a server problem is retried next time, not replaced");
});

// ---------- Emulator games ----------
// A ROM folder laid out the way front-ends do (a folder per system), plus files whose header names their system.
string MakeRomFolder()
{
    var roms = Path.Combine(Directory.CreateTempSubdirectory("lib-").FullName, "ROMs"); // its own parent: no emulator folders next to it
    void F(string rel, byte[]? bytes = null, string? text = null)
    {
        var p = Path.Combine(roms, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        if (text is not null) File.WriteAllText(p, text); else File.WriteAllBytes(p, bytes ?? new byte[] { 1, 2, 3 });
    }
    F("snes/Super Mario World (USA).sfc");
    F("snes/Legend of Zelda, The - A Link to the Past (USA).sfc");
    F("snes/Tetris Attack (USA) [!].smc");
    F("snes/readme.txt", text: "not a game");
    F("psx/Final Fantasy VII (USA) (Disc 1).chd"); F("psx/Final Fantasy VII (USA) (Disc 2).chd"); F("psx/Final Fantasy VII (USA) (Disc 3).chd");
    F("psx/Crash Bandicoot (USA).cue", text: "FILE \"Crash Bandicoot (USA).bin\" BINARY\n  TRACK 01 MODE2/2352\n");
    F("psx/Crash Bandicoot (USA).bin");
    F("psx/Metal Gear Solid (USA).m3u", text: "MGS/Metal Gear Solid (USA) (Disc 1).chd\nMGS/Metal Gear Solid (USA) (Disc 2).chd\n");
    F("psx/MGS/Metal Gear Solid (USA) (Disc 1).chd"); F("psx/MGS/Metal Gear Solid (USA) (Disc 2).chd");
    F("psx/bios/scph1001.bin");
    F("psx/.hidden/Secret (USA).chd");
    F("gb/Tetris (World) (Rev 1).gb"); F("gb/Tetris (Japan).gb");
    F("Nintendo - Game Boy Advance/Pokemon - Emerald Version (USA, Europe).gba");
    F("switch/Zelda BOTW [01007EF00011E000][v0].nsp"); F("switch/Zelda BOTW [01007EF00011E800][v786432].nsp");
    F("Mixed/Metroid Fusion (USA).gba");
    F("Mixed/Unknown Game.iso", new byte[0x9000]);
    F("Mixed/README.md", text: "# notes");
    var gc = new byte[0x9000]; gc[0x1C] = 0xC2; gc[0x1D] = 0x33; gc[0x1E] = 0x9F; gc[0x1F] = 0x3D;
    F("Mixed/Super Mario Sunshine (USA).iso", gc);
    var rvz = new byte[0x60]; "RVZ"u8.CopyTo(rvz); rvz[3] = 1; rvz[0x4B] = 2;
    F("Mixed/Mario Kart Wii (USA).rvz", rvz);
    F("ps3/Demons Souls/PS3_GAME/USRDIR/EBOOT.BIN");
    F("ps3/Demons Souls/PS3_GAME/PARAM.SFO", Sfo(("CATEGORY", "DG"), ("TITLE", "Demon's Souls™")));
    F("ps3/Demons Souls/PS3_GAME/USRDIR/data/other.iso");
    return roms;
}

Test("Emulator systems: folder names and file types name the system; shared types need a folder", () =>
{
    Eq("snes", EmulatorCatalog.SystemOfFolder("SNES")?.Id);
    Eq("gba", EmulatorCatalog.SystemOfFolder("Nintendo - Game Boy Advance")?.Id);
    Eq("ps2", EmulatorCatalog.SystemOfFolder("PlayStation 2")?.Id);
    Eq("genesis", EmulatorCatalog.SystemOfFolder("megadrive")?.Id);
    Eq(null, EmulatorCatalog.SystemOfFolder("My Games")?.Id);
    Eq("snes", EmulatorCatalog.SystemOfExtension(".SFC")?.Id);
    Eq("switch", EmulatorCatalog.SystemOfExtension(".nsp")?.Id);
    Eq("gc", EmulatorCatalog.SystemOfExtension(".gcm")?.Id);
    Eq("wii", EmulatorCatalog.SystemOfExtension(".wbfs")?.Id);
    foreach (var shared in new[] { ".iso", ".bin", ".chd", ".zip", ".md", ".cue", ".rvz" })
        Eq(null, EmulatorCatalog.SystemOfExtension(shared)?.Id, shared);
    foreach (var s in EmulatorCatalog.Systems)
        foreach (var c in s.Emulators) True(EmulatorCatalog.FindEmulator(c.EmulatorId) is not null, $"{s.Id}: unknown emulator {c.EmulatorId}");
});

Test("ROM scan: titles, one entry per multi-disc game, cue/bin and m3u, headers, Switch updates, PS3 folders", () =>
{
    var roms = MakeRomFolder();
    var scan = RomScanner.Scan(new[] { roms, Path.Combine(roms, "not-there") });
    string Games(string system) => string.Join(" | ", scan.Games.Where(g => g.SystemId == system).Select(g => g.Title).Order(StringComparer.Ordinal));
    Eq("Super Mario World | Tetris Attack | The Legend of Zelda: A Link to the Past", Games("snes"));
    Eq("Crash Bandicoot | Final Fantasy VII | Metal Gear Solid", Games("psx"), "discs, cue tracks and the bios folder");
    True(scan.Games.Single(g => g.Title == "Final Fantasy VII").Path.EndsWith("(Disc 1).chd"), "disc 1 starts it");
    True(scan.Games.Single(g => g.Title == "Crash Bandicoot").Path.EndsWith(".cue"), "the cue sheet, not its track");
    True(scan.Games.Single(g => g.Title == "Metal Gear Solid").Path.EndsWith(".m3u"), "the playlist, not its discs");
    Eq("Tetris (Japan) | Tetris (World) (Rev 1)", Games("gb"), "same title twice: file names");
    Eq("Metroid Fusion | Pokemon: Emerald Version", Games("gba"), "No-Intro folder name and a .gba outside a system folder");
    Eq("Zelda BOTW", Games("switch"), "the update is left out");
    Eq("Super Mario Sunshine", Games("gc"), "GameCube disc header");
    Eq("Mario Kart Wii", Games("wii"), "RVZ disc type");
    Eq("Demon's Souls™", Games("ps3"), "PS3 game folder, title from PARAM.SFO");
    True(scan.Games.Single(g => g.SystemId == "ps3").Path.EndsWith("EBOOT.BIN"), "PS3: EBOOT.BIN is opened");
    Eq(1, scan.Unclear.Count, "the unknown .iso (README.md is not a game)");
    Eq(1, scan.MissingFolders.Count);
    Eq(14, scan.Games.Count);
});

Test("ROM scan: names", () =>
{
    Eq("The Legend of Zelda: A Link to the Past", RomScanner.CleanTitle("Legend of Zelda, The - A Link to the Past (USA) (Rev 1)"));
    Eq("Super Mario Bros. 3", RomScanner.CleanTitle("Super Mario Bros. 3 (USA) [!]"));
    Eq("The Addams Family", RomScanner.CleanTitle("Addams Family, The (Europe)"));
    Eq("Sonic the Hedgehog 2", RomScanner.CleanTitle("Sonic_the_Hedgehog_2"));
    Eq("Pokemon: Yellow Version - Special Pikachu Edition", RomScanner.CleanTitle("Pokemon - Yellow Version - Special Pikachu Edition (USA, Europe) (CGB+SGB Enhanced)"));
    Eq((2, "Final Fantasy IX (USA)"), RomScanner.DiscOf("Final Fantasy IX (USA) (Disc 2)"));
    True(RomScanner.IsSwitchUpdateOrDlc("Game [0100ABCD0000E800][v65536]") && !RomScanner.IsSwitchUpdateOrDlc("Game [0100ABCD0000E000][v0]"), "title ids");
    Eq("Demon's Souls", RomScanner.ParseSfo(Sfo(("TITLE", "Demon's Souls"), ("CATEGORY", "DG")))!["TITLE"]);
});

Test("Emulator finder: exes in your folders and next to the ROM folder, RetroArch cores, best emulator per system", () =>
{
    var root = Directory.CreateTempSubdirectory("fx-").FullName;
    void Exe(string rel) { var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, new byte[] { 0x4D, 0x5A }); }
    Exe("Tools/RetroArch-Win64/retroarch.exe");
    Exe("Tools/RetroArch-Win64/cores/snes9x_libretro.dll");
    Exe("Tools/RetroArch-Win64/cores/mednafen_psx_hw_libretro.dll");
    Exe("Emulation/Emulators/Dolphin-x64/Dolphin.exe");          // next to the ROM folder (RetroBat / LaunchBox layout)
    Exe("Emulation/Emulators/duckstation/duckstation-qt-x64-ReleaseLTCG.exe");
    Directory.CreateDirectory(Path.Combine(root, "Emulation", "roms"));
    var found = EmulatorFinder.Find(new[] { Path.Combine(root, "Tools") }, new[] { Path.Combine(root, "Emulation", "roms") }, searchThisPc: false);
    Eq("dolphin,duckstation,retroarch", string.Join(",", found.Exes.Keys.Order(StringComparer.Ordinal)));

    var snes = found.For(EmulatorCatalog.System("snes")!)!;
    Eq("RetroArch (core snes9x)", snes.Describe);
    var rom = @"D:\ROMs\snes\Super Mario World (USA).sfc";
    Eq($"-L|{Path.Combine(Path.GetDirectoryName(found.Exes["retroarch"])!, "cores", "snes9x_libretro.dll")}|{rom}", string.Join("|", snes.ArgumentsFor(rom)));
    Eq("DuckStation", found.For(EmulatorCatalog.System("psx")!)!.Describe, "the standalone emulator first");
    Eq("-b|-e|x.rvz", string.Join("|", found.For(EmulatorCatalog.System("wii")!)!.ArgumentsFor("x.rvz")));
    Eq(null, found.For(EmulatorCatalog.System("genesis")!), "RetroArch without a Genesis core");
    True(found.Advice(EmulatorCatalog.System("genesis")!).Contains("download the genesis_plus_gx core"), found.Advice(EmulatorCatalog.System("genesis")!));
    True(found.Advice(EmulatorCatalog.System("ps3")!).StartsWith("Install RPCS3"), found.Advice(EmulatorCatalog.System("ps3")!));

    var state = Directory.CreateTempSubdirectory("state-").FullName;
    found.Save(state);
    Eq(found.Exes["dolphin"], FoundEmulators.Load(state).Exes["dolphin"], "remembered for Play");
    int searches = 0;
    Eq("Dolphin", Launcher.ChooseEmulator(EmulatorCatalog.System("gc")!, state, () => { searches++; return new FoundEmulators(); })!.Describe);
    Eq(0, searches, "Play uses what the sync found");
    Eq(null, Launcher.ChooseEmulator(EmulatorCatalog.System("ps3")!, state, () => { searches++; return new FoundEmulators(); }));
    Eq(1, searches, "nothing saved for it: the PC is searched again");
});

Test("Emulator games: only systems with an emulator; the link and shortcut id round-trip", () =>
{
    var roms = MakeRomFolder();
    var emus = Directory.CreateTempSubdirectory("emu-").FullName;
    Directory.CreateDirectory(Path.Combine(emus, "RetroArch", "cores"));
    File.WriteAllBytes(Path.Combine(emus, "RetroArch", "retroarch.exe"), new byte[1]);
    File.WriteAllBytes(Path.Combine(emus, "RetroArch", "cores", "snes9x_libretro.dll"), new byte[1]);
    var lib = EmulatorLibrary.Read(new[] { roms }, new[] { emus }, searchThisPc: false);
    Eq(3, lib.Games.Count, "the three SNES games");
    True(lib.Complete, "folder there");
    True(lib.Lines[0].StartsWith($"Emulator games ({roms}): 3 games for 1 system"), lib.Lines[0]);
    True(lib.Lines.Any(l => l.StartsWith("[!!] PlayStation:") && l.Contains("download the swanstation core")), "PS1 needs a core");
    True(lib.Lines.Any(l => l.StartsWith("[!!] 1 file not added") && l.Contains(".iso")), "unclear file reported");
    Eq(14, lib.RomPaths.Count, "every game file, also those without an emulator");

    var g = lib.Games.Single(x => x.Title == "Super Mario World");
    Eq("SNES", g.StoreLabel);
    Eq($"emulator://snes/{g.Key}", g.LaunchUrl);
    Eq(("snes", g.Key), EmulatorLink.Parse(g.LaunchUrl)!.Value);
    Eq(g.Id, ManagedShortcut.IdOf(selfTarget.LaunchOptionsForUrl(g.LaunchUrl)), "the sync recognises its shortcut");
    Eq(null, EmulatorLink.Parse("emulator://amiga/x.adf"), "unknown system");
});

Test("Plan: emulator games are added with their system on a name clash, never dropped as \"one copy\", removed when their file is gone", () =>
{
    var sf = ShortcutsFile.CreateEmpty();
    LibraryGame Emu(string system, string label, string path, string title) =>
        new(GameSource.Emulator, path, title, true, null, EmulatorLink.Make(system, path), Platform: label);
    var tetrisGb = Emu("gb", "Game Boy", @"D:\ROMs\gb\Tetris.gb", "Tetris");
    var tetrisNes = Emu("nes", "NES", @"D:\ROMs\nes\Tetris.nes", "Tetris");
    var smw = Emu("snes", "SNES", @"D:\ROMs\snes\Super Mario World (USA).sfc", "Super Mario World");
    var o = new SyncOptions { Sources = new HashSet<GameSource> { GameSource.Emulator }, OneCopy = true };
    var plan = Sync.Plan(new[] { tetrisGb, tetrisNes, smw }, sf, o, selfTarget, new Dictionary<string, uint> { [smw.Id] = 1 }, new HashSet<uint> { 1 });
    Eq("Super Mario World,Tetris,Tetris (NES)", string.Join(",", plan.ToAdd.Select(plan.NameOf).Order(StringComparer.Ordinal)));

    // Steam ROM Manager's shortcut for the same file: not added twice
    var srm = ShortcutsFile.NewEntry("Super Mario World", "\"C:\\RetroArch\\retroarch.exe\"", "\"C:\\RetroArch\"",
        $"-L cores\\snes9x_libretro.dll \"{smw.Key}\"", "", 0);
    sf.Add(srm);
    plan = Sync.Plan(new[] { smw }, sf, o, selfTarget);
    Eq(0, plan.ToAdd.Count);
    True(plan.Present.Any(p => ReferenceEquals(p.Entry, srm)), "it goes in the Emulator collection");

    // a file that's gone, one whose system has no emulator now, and an unknown ROM folder
    sf = ShortcutsFile.CreateEmpty();
    var gone = Emu("gb", "Game Boy", @"D:\ROMs\gb\Gone.gb", "Gone");
    var noEmu = Emu("psx", "PS1", @"D:\ROMs\psx\Crash.cue", "Crash");
    foreach (var g in new[] { gone, noEmu }) sf.Add(ShortcutsFile.NewEntry(g.Title, selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(g.LaunchUrl), "", 0));
    var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { noEmu.Key };
    plan = Sync.Plan(Array.Empty<LibraryGame>(), sf, o, selfTarget, emulatorRoms: files);
    Eq("Gone", string.Join(",", plan.ToRemove.Select(r => r.Entry.GetString("AppName"))));
    Eq(0, Sync.Plan(Array.Empty<LibraryGame>(), sf, o, selfTarget, ownedUnknown: new HashSet<GameSource> { GameSource.Emulator }, emulatorRoms: files).ToRemove.Count,
        "ROM folder not there: nothing removed");
    Eq(0, Sync.Plan(Array.Empty<LibraryGame>(), sf, new SyncOptions(), selfTarget, emulatorRoms: files).ToRemove.Count, "emulator games not picked: left alone");
});

Test("SteamGridDB answers: the exact title wins, else the first game; images taken down are skipped", () =>
{
    var search = """{"success":true,"data":[{"id":1,"name":"Zelda II"},{"id":2,"name":"The Legend of Zelda: A Link to the Past"}]}""";
    Eq(2, SteamGridDb.PickGame(search, "The Legend of Zelda - A Link to the Past"));
    Eq(1, SteamGridDb.PickGame(search, "Zelda"));
    Eq(null, SteamGridDb.PickGame("""{"success":true,"data":[]}""", "x"));
    Eq("https://cdn2.steamgriddb.com/grid/b.png", SteamGridDb.FirstImage("""{"success":true,"data":[{"url":"https://cdn2.steamgriddb.com/grid/a.png?"},{"url":"https://cdn2.steamgriddb.com/grid/b.png"}]}"""));
});

Test("Menu: emulator games question, the folder window and the console, remembered settings", () =>
{
    var dir = Directory.CreateTempSubdirectory("roms-").FullName;
    string? Pick(string t, string i) => dir;
    string? NoWindow(string t, string i) => null;
    var r = Menu.AskEmulators(false, Array.Empty<string>(), new StringReader("1\n"), TextWriter.Null, Pick);
    Eq((true, dir), (r.On, r.Folders.Single()));
    r = Menu.AskEmulators(true, new[] { dir }, new StringReader("\n"), TextWriter.Null, NoWindow);
    Eq((true, 1), (r.On, r.Folders.Count), "Enter keeps it on");
    r = Menu.AskEmulators(true, new[] { dir }, new StringReader("3\n"), TextWriter.Null, NoWindow);
    Eq(false, r.On);
    r = Menu.AskEmulators(false, Array.Empty<string>(), new StringReader("\n"), TextWriter.Null, Pick);
    Eq(false, r.On, "off by default");
    var other = Directory.CreateTempSubdirectory("roms2-").FullName;
    r = Menu.AskEmulators(true, new[] { dir }, new StringReader($"2\nnot a folder\n{other}\n"), TextWriter.Null, NoWindow);
    Eq((true, other), (r.On, r.Folders.Single()), "window closed: typed in the console");

    var state = Directory.CreateTempSubdirectory("state-").FullName;
    var s = new Settings { Sources = new HashSet<GameSource> { GameSource.Epic, GameSource.Emulator }, RomFolders = new() { dir },
        EmulatorFolders = new() { other }, SteamGridDbKey = "abc" };
    s.Save(state);
    var back = Settings.Load(state);
    True(back.Sources.SetEquals(s.Sources), "sources");
    Eq(dir, back.RomFolders.Single()); Eq(other, back.EmulatorFolders.Single()); Eq("abc", back.SteamGridDbKey);
    True(Menu.ParseSourceList("epic,emulators")!.SetEquals(new[] { GameSource.Epic, GameSource.Emulator }), "--sources emulators");
    var all = new Settings { Sources = new HashSet<GameSource>(SyncOptions.AllSources) { GameSource.Emulator }, RomFolders = new() { dir } };
    True(all.AllSources, "all launchers and emulator games: still \"all of them\"");
    all.Save(state);
    True(Settings.Load(state).Sources.SetEquals(all.Sources), "\"all\" keeps emulator games on");
});

TestAsync("End to end: emulator games get shortcuts, SteamGridDB artwork and icons, and the \"Emulator\" collection; a second run changes nothing", async () =>
{
    // web server for the images SteamGridDB points at
    int port = 20000 + Random.Shared.Next(2000);
    using var listener = new System.Net.HttpListener();
    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    listener.Start();
    _ = Task.Run(async () =>
    {
        while (listener.IsListening)
        {
            System.Net.HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch { break; }
            byte[] body = ctx.Request.Url!.AbsolutePath.EndsWith(".png")
                ? new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0 } : new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1 };
            ctx.Response.OutputStream.Write(body); ctx.Response.Close();
        }
    });
    var sgdb = new FakeSteamGridDb($"http://127.0.0.1:{port}");

    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var user = new SteamUser("1", Path.Combine(root, "Steam", "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    File.Copy(Fixture("collections_synced.json"), user.CollectionsPath);
    var roms = Path.Combine(root, "ROMs");
    Directory.CreateDirectory(Path.Combine(roms, "snes"));
    File.WriteAllBytes(Path.Combine(roms, "snes", "Super Mario World (USA).sfc"), new byte[16]);
    File.WriteAllBytes(Path.Combine(roms, "snes", "Homebrew Thing.sfc"), new byte[16]);
    var emus = Path.Combine(root, "Emulators", "RetroArch");
    Directory.CreateDirectory(Path.Combine(emus, "cores"));
    File.WriteAllBytes(Path.Combine(emus, "retroarch.exe"), new byte[1]);
    File.WriteAllBytes(Path.Combine(emus, "cores", "snes9x_libretro.dll"), new byte[1]);

    SyncOptions Options() => new()
    {
        StoreNotes = true, Target = selfTarget, SteamRunning = () => false, Sources = new HashSet<GameSource> { GameSource.Emulator },
        StateDir = Path.Combine(root, "state"), BackupRoot = Path.Combine(root, "b"), ScanLaunchers = (_, _) => new(),
        RomFolders = new[] { roms }, SearchPcForEmulators = false, SteamGridDbKey = "key", SteamGridDbHandler = sgdb,
        HttpGet = (_, _) => Task.FromResult<string?>("{}"),
    };
    var steam = new SteamInstall(Path.Combine(root, "Steam"));
    Eq(0, await Sync.RunAsync(null, steam, user, Options()));

    var entries = ShortcutsFile.Load(user.ShortcutsPath).Entries;
    Eq("Homebrew Thing,Super Mario World", string.Join(",", entries.Select(e => e.GetString("AppName")).Order(StringComparer.Ordinal)));
    var smw = entries.Single(e => e.GetString("AppName") == "Super Mario World");
    Eq($"play \"emulator://snes/{Path.Combine(roms, "snes", "Super Mario World (USA).sfc")}\"", smw.GetString("LaunchOptions"));
    uint id = ShortcutsFile.ShortIdOf(smw);
    foreach (var slot in new[] { $"{id}p.jpg", $"{id}.jpg", $"{id}_hero.jpg", $"{id}_logo.png", $"{id}_icon.png" })
        True(File.Exists(Path.Combine(user.GridDir, slot)), $"image {slot}");
    Eq(Path.Combine(user.GridDir, $"{id}_icon.png"), smw.GetString("icon"), "SteamGridDB's icon on the shortcut");
    var collection = CollectionValue(File.ReadAllText(user.CollectionsPath), "Emulator");
    True(collection.Contains(id.ToString()) && collection.Contains(ShortcutsFile.ShortIdOf(entries.Single(e => e.GetString("AppName") == "Homebrew Thing")).ToString()),
        "both in \"Emulator\"");
    True(!Directory.Exists(user.NotesDir) || Directory.GetFiles(user.NotesDir).Length == 0, "no Steam Store note for emulator games");
    Eq(emus, Path.GetDirectoryName(FoundEmulators.Load(Path.Combine(root, "state")).Exes["retroarch"]), "emulators remembered for Play");

    int asked = sgdb.Asked;
    var shortcutsBefore = File.ReadAllBytes(user.ShortcutsPath);
    var collectionsBefore = File.ReadAllText(user.CollectionsPath);
    Eq(0, await Sync.RunAsync(null, steam, user, Options()));
    Eq(asked, sgdb.Asked, "SteamGridDB answers remembered");
    True(shortcutsBefore.AsSpan().SequenceEqual(File.ReadAllBytes(user.ShortcutsPath)), "shortcuts unchanged");
    Eq(collectionsBefore, File.ReadAllText(user.CollectionsPath), "collections unchanged");

    File.Delete(Path.Combine(roms, "snes", "Homebrew Thing.sfc"));
    Eq(0, await Sync.RunAsync(null, steam, user, Options()));
    Eq("Super Mario World", string.Join(",", ShortcutsFile.Load(user.ShortcutsPath).Entries.Select(e => e.GetString("AppName"))), "deleted file: shortcut removed");
    listener.Stop();
});

static byte[] Sfo(params (string Key, string Value)[] fields)
{
    var keys = new List<byte>(); var data = new List<byte>(); var index = new List<byte>();
    foreach (var (k, v) in fields)
    {
        var value = Encoding.UTF8.GetBytes(v + "\0");
        index.AddRange(BitConverter.GetBytes((ushort)keys.Count)); index.AddRange(BitConverter.GetBytes((ushort)0x0204));
        index.AddRange(BitConverter.GetBytes(value.Length)); index.AddRange(BitConverter.GetBytes(value.Length)); index.AddRange(BitConverter.GetBytes(data.Count));
        keys.AddRange(Encoding.ASCII.GetBytes(k + "\0")); data.AddRange(value);
    }
    int keyStart = 20 + index.Count, dataStart = keyStart + keys.Count;
    var head = new List<byte> { 0, (byte)'P', (byte)'S', (byte)'F', 1, 1, 0, 0 };
    head.AddRange(BitConverter.GetBytes(keyStart)); head.AddRange(BitConverter.GetBytes(dataStart)); head.AddRange(BitConverter.GetBytes(fields.Length));
    return head.Concat(index).Concat(keys).Concat(data).ToArray();
}

// ---------- GOG (through Heroic) ----------
string GogLibraryJson(params (string id, string title, bool dlc)[] games)
{
    var list = games.Select(g => new Dictionary<string, object?>
    {
        ["app_name"] = g.id, ["title"] = g.title, ["runner"] = "gog", ["is_installed"] = false,
        ["install"] = new Dictionary<string, object?> { ["is_dlc"] = g.dlc },
        ["art_square"] = $"https://images.gog-statics.com/{g.id}_vertical.jpg",
        ["art_cover"] = $"https://images.gog-statics.com/{g.id}_wide.jpg",
        ["art_background"] = $"https://images.gog-statics.com/{g.id}_bg.webp",
        ["art_icon"] = $"https://images.gog-statics.com/{g.id}_icon.jpg",
    }).ToList();
    // Heroic's own entry for the Galaxy runtimes, as library.ts writes it
    list.Insert(0, new Dictionary<string, object?>
    {
        ["app_name"] = "gog-redist", ["title"] = "Galaxy Common Redistributables", ["runner"] = "gog", ["is_installed"] = true,
        ["install"] = new Dictionary<string, object?> { ["is_dlc"] = true },
        ["art_cover"] = "https://images.gog-statics.com/516af877f6a03199526d1ce5a76358b8f85f6b828764cf46c820f77ae8832fc5.jpg",
    });
    return JsonSerializer.Serialize(new Dictionary<string, object> { ["games"] = list });
}
const string GogInstalledJson = """{"installed":[{"platform":"windows","executable":"","install_path":"C:\\Games\\GOG\\Cyberpunk 2077","install_size":"70 GiB","is_dlc":false,"version":"2.3","appName":"1423049311","installedDLCs":[],"language":"en-US","versionEtag":"x","buildId":"1"}]}""";

Test("GOG library: Heroic's cache is read; DLC and the Galaxy runtimes left out; installed from gog_store; images", () =>
{
    var raw = HeroicInstall.ParseGogLibrary(GogLibraryJson(("1423049311", "Cyberpunk 2077 ", false), ("1207664643", "The Witcher 3: Wild Hunt", false),
        ("1256837418", "Cyberpunk 2077: Phantom Liberty", true)));
    Eq(4, raw.Count);
    True(raw.Single(g => g.AppName == "gog-redist").IsDlc, "Galaxy runtimes count as DLC");
    var installed = HeroicInstall.ParseGogInstalled(GogInstalledJson);
    Eq(@"C:\Games\GOG\Cyberpunk 2077", installed["1423049311"]);
    var games = GogLibrary.FromHeroic(raw, installed);
    Eq("Cyberpunk 2077,The Witcher 3: Wild Hunt", string.Join(",", games.Select(g => g.Title)), "titles trimmed, no DLC, no runtimes");
    var cp = games[0];
    Eq("gog:1423049311", cp.Id);
    True(cp.IsInstalled && cp.InstallDir == @"C:\Games\GOG\Cyberpunk 2077", "installed, with its folder");
    True(!games[1].IsInstalled && games[1].InstallDir is null, "Witcher 3 not installed");
    Eq("heroic://launch?appName=1423049311&runner=gog", cp.LaunchUrl);
    Eq("https://images.gog-statics.com/1423049311_vertical.jpg", cp.ArtPortrait);
    Eq("https://images.gog-statics.com/1423049311_wide.jpg", cp.ArtWide);
    Eq("https://images.gog-statics.com/1423049311_bg.jpg", cp.ArtHero, "background asked as JPEG, not WebP");
    Eq("https://images.gog-statics.com/1423049311_icon.jpg", cp.ArtIcon);
    Eq("https://example.com/a.webp", GogLibrary.AsJpeg("https://example.com/a.webp"), "only GOG's image server is asked for another format");
    Eq(0, HeroicInstall.ParseGogLibrary("{}").Count);
    Eq(0, HeroicInstall.ParseGogInstalled("""{"installed":{}}""").Count);
    True(cp.ViaHeroic && !cp.FromEpic, "runs through Heroic, not an Epic game");
});

Test("Shortcut identity: GOG links (ours and Heroic's own); a GOG Galaxy shortcut is someone else's", () =>
{
    Eq("gog:1423049311", ManagedShortcut.IdOf(selfTarget.LaunchOptionsForUrl(LibraryGame.GogUrl("1423049311"))));
    Eq("gog:1423049311", ManagedShortcut.IdOf("--no-gui \"heroic://launch?appName=1423049311&runner=gog\""), "Heroic's own Add to Steam");
    Eq("gog:1423049311", ManagedShortcut.IdOf("\"C:\\t\\SteamLibraryHub.dll\" play \"heroic://launch?appName=1423049311&runner=gog\""), "dotnet + dll form");
    Eq("epic:Curry", ManagedShortcut.IdOf(selfTarget.LaunchOptionsFor("Curry")), "Epic unchanged");
    Eq(null, ManagedShortcut.IdOf("\"heroic://launch?appName=1423049311&runner=gogx\""), "other runner");
    Eq(GameSource.Gog, LibraryGame.SourceOfId("gog:1"));
    Eq(GameSource.Epic, LibraryGame.SourceOfId("epic:Curry"));
    const string galaxy = "\"C:\\Program Files (x86)\\GOG Galaxy\\GalaxyClient.exe\"";
    True(ManagedShortcut.IsGogGalaxyShortcutFor(galaxy, "/command=runGame /gameId=1423049311 /path=\"C:\\GOG Games\\Cyberpunk 2077\"", "1423049311"), "BoilR / Playnite");
    True(ManagedShortcut.IsGogGalaxyShortcutFor("\"explorer.exe\"", "goggalaxy://openGameView/1423049311", "1423049311"), "goggalaxy:// link");
    True(!ManagedShortcut.IsGogGalaxyShortcutFor(galaxy, "/command=runGame /gameId=14230493119", "1423049311"), "other id");
});

Test("Plan: GOG games point at the same program as Epic; Heroic's own GOG shortcut is updated, not doubled; prune; names", () =>
{
    var sf = ShortcutsFile.CreateEmpty();
    // Heroic's "Add to Steam" made this one
    sf.Add(ShortcutsFile.NewEntry("The Witcher 3: Wild Hunt", heroicTarget.Exe, heroicTarget.StartDir, "--no-gui \"heroic://launch?appName=1207664643&runner=gog\"", "", 0));
    // a GOG game no longer in the library, synced before
    sf.Add(ShortcutsFile.NewEntry("Gone", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(LibraryGame.GogUrl("1")), "", 0));
    // a shortcut BoilR made to GOG Galaxy
    sf.Add(ShortcutsFile.NewEntry("Disco Elysium", "\"C:\\GOG Galaxy\\GalaxyClient.exe\"", "", "/command=runGame /gameId=1771589310", "", 0));
    var gog = GogLibrary.FromHeroic(HeroicInstall.ParseGogLibrary(GogLibraryJson(
        ("1207664643", "The Witcher 3: Wild Hunt", false), ("1423049311", "Hades", false), ("1771589310", "Disco Elysium", false))),
        new Dictionary<string, string>());
    var lib = gog.Concat(Lib(HeroicInstall.ParseLibrary(HeroicLibraryJson(("Min", "Hades", false, false, null))))).ToList();
    var o = new SyncOptions { Prune = true, UrlTarget = new ShortcutTarget("\"other.exe\"", "\"o\"", "play ") };

    var plan = Sync.Plan(lib, sf, o, selfTarget);
    Eq("The Witcher 3: Wild Hunt", plan.ToUpdate.Single().Game.Title, "Heroic's shortcut is adopted and retargeted");
    Eq("Hades,Hades (GOG)", string.Join(",", plan.ToAdd.Select(plan.NameOf).Order(StringComparer.Ordinal)), "the GOG copy gets the store name");
    Eq("Hades", plan.NameOf(plan.ToAdd.Single(g => g.FromEpic)), "the Epic copy keeps its name");
    Eq("Gone (no longer in your GOG library)", string.Join(",", plan.ToRemove.Select(r => $"{r.Entry.GetString("AppName")} ({r.Reason})")));
    True(plan.Skipped.Single().Reason.Contains("via GOG Galaxy"), plan.Skipped.Single().Reason);
    Eq("GOG", plan.Present.Single().Game.StoreLabel);

    foreach (var (g, e) in plan.ToUpdate) ShortcutsFile.Refresh(e, plan.NameOf(g), selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsForUrl(g.LaunchUrl));
    Eq(selfTarget.Exe, sf.Entries[0].GetString("Exe"), "GOG games use the Epic target (this tool), not the Ubisoft/EA one");
    Eq("play \"heroic://launch?appName=1207664643&runner=gog\"", sf.Entries[0].GetString("LaunchOptions"));

    var noGog = Sync.Plan(lib, sf, new SyncOptions { Prune = true, Sources = new HashSet<GameSource> { GameSource.Epic } }, selfTarget);
    Eq(0, noGog.ToRemove.Count + noGog.ToUpdate.Count, "GOG not picked: its shortcuts stay as they are");
    Eq(0, Sync.Plan(lib, sf, o, selfTarget, ownedUnknown: new HashSet<GameSource> { GameSource.Gog }).ToRemove.Count, "GOG library unknown: nothing pruned");
});

TestAsync("Steam id of a GOG game: GOG GamesDB's gog platform first, then the Steam Store search", async () =>
{
    var asked = new List<string>();
    Task<string?> Fake(string url, CancellationToken _)
    {
        lock (asked) asked.Add(url);
        return Task.FromResult<string?>(url.Contains("/platforms/gog/external_releases/1622602219") ? GamesDbAbzu
            : url.Contains("gamesdb") ? "{}" : """{"items":[{"type":"app","name":"Gwent: The Witcher Card Game","id":1284410}]}""");
    }
    using var store = new SteamStore(Directory.CreateTempSubdirectory("hss-").FullName, Fake);
    var abzu = new LibraryGame(GameSource.Gog, "1622602219", "ABZU", false, null, LibraryGame.GogUrl("1622602219"));
    Eq(384190u, await store.ResolveAsync(abzu, CancellationToken.None));
    Eq("https://gamesdb.gog.com/platforms/gog/external_releases/1622602219", asked.Single());
    var gwent = new LibraryGame(GameSource.Gog, "1971477531", "Gwent: The Witcher Card Game", false, null, LibraryGame.GogUrl("1971477531"));
    Eq(1284410u, await store.ResolveAsync(gwent, CancellationToken.None), "not linked in GamesDB: exact title on the Steam Store");
    asked.Clear();
    Eq(384190u, await store.ResolveAsync(abzu, CancellationToken.None));
    Eq(0, asked.Count, "remembered");
});

Test("Icons: Steam's icon first, then GOG's own square icon", () =>
{
    var withIcon = new LibraryGame(GameSource.Gog, "1", "A", false, null, LibraryGame.GogUrl("1"), ArtIcon: "https://images.gog-statics.com/i.jpg");
    var steamIcons = new Dictionary<uint, string[]> { [5] = new[] { "https://steam/icon.jpg" } };
    Eq("https://steam/icon.jpg,https://images.gog-statics.com/i.jpg",
        string.Join(",", Sync.IconCandidates(withIcon, new Dictionary<string, uint> { ["gog:1"] = 5 }, steamIcons)));
    Eq("https://images.gog-statics.com/i.jpg", string.Join(",", Sync.IconCandidates(withIcon, new Dictionary<string, uint>(), steamIcons)), "not on Steam");
    var epic = Lib(HeroicInstall.ParseLibrary(HeroicLibraryJson(("Curry", "ABZU", false, false, null))))[0];
    Eq(0, Sync.IconCandidates(epic, new Dictionary<string, uint>(), steamIcons).Length, "nothing to offer");
});

TestAsync("Images: a GOG game's background is its banner when Steam has none", async () =>
{
    var grid = Directory.CreateTempSubdirectory("hss-").FullName;
    var state = ArtworkState.Load(grid, "1");
    using var art = new Artwork(grid, state, handler: new FakeImages("https://steam/tall", "https://steam/header", "https://gog/bg.jpg"));
    var r = await art.RefreshAsync(9, "https://steam/tall", "https://steam/header", "https://steam/logo", CancellationToken.None,
        "https://steam/hero", "https://gog/tall", "https://gog/wide", "https://gog/bg.jpg");
    Eq(0, r.Failed);
    Eq("https://gog/bg.jpg", state.Get("9_hero")!.Value.Source);
    Eq("builtin:transparent-logo", state.Get("9_logo")!.Value.Source, "no logo: the title text is hidden");
});

Test("GOG install from Steam: waits for Heroic to list the game; gives up only when Heroic stays closed", () =>
{
    int polls = 0;
    bool Installed() => ++polls >= 4;
    var sleeps = new List<TimeSpan>();
    True(Launcher.WaitForGogInstall(Installed, () => true, sleeps.Add, TimeSpan.FromSeconds(3)), "installed while Heroic runs");
    Eq(3, sleeps.Count);
    int checks = 0;
    var running = new Queue<bool>(new[] { true, false, true, false, false, false, false, false });
    True(!Launcher.WaitForGogInstall(() => { checks++; return false; }, () => running.Dequeue(), _ => { }, TimeSpan.Zero),
        "Heroic closed for good: stop waiting");
    Eq(0, running.Count, "a short gap (Heroic restarting) doesn't count");
    True(Launcher.WaitForGogInstall(() => true, () => false, _ => throw new Exception("no wait"), TimeSpan.Zero), "already installed");
});

TestAsync("End to end with GOG: shortcuts through this tool, \"GOG\" collection, \"Installed\", second run changes nothing", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var steamRoot = Path.Combine(root, "Steam");
    var user = new SteamUser("12345678", Path.Combine(steamRoot, "userdata", "12345678"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    File.Copy(Fixture("collections.json"), user.CollectionsPath);
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    Directory.CreateDirectory(Path.Combine(heroicData, "gog_store"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "gog_library.json"), GogLibraryJson(
        ("1423049311", "Cyberpunk 2077", false), ("1207664643", "The Witcher 3: Wild Hunt", false), ("1256837418", "Phantom Liberty", true)));
    File.WriteAllText(Path.Combine(heroicData, "gog_store", "installed.json"), GogInstalledJson);
    var exe = Path.Combine(root, "heroic-app", "Heroic.exe");
    Directory.CreateDirectory(Path.GetDirectoryName(exe)!); File.WriteAllText(exe, "");
    var heroic = HeroicInstall.Locate(exe, heroicData);
    var steam = new SteamInstall(steamRoot);
    var opts = new SyncOptions
    {
        Artwork = false, StoreNotes = false, Target = selfTarget, Sources = new HashSet<GameSource> { GameSource.Gog },
        StateDir = Path.Combine(root, "state"), SteamRunning = () => false, ScanLaunchers = (_, _) => new(), BackupRoot = Path.Combine(root, "backups"),
    };

    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    var sf = ShortcutsFile.Load(user.ShortcutsPath);
    Eq("Assassins Creed: Valhalla,Cyberpunk 2077,The Witcher 3: Wild Hunt", string.Join(",", sf.Entries.Select(e => e.GetString("AppName"))));
    var cp = sf.Entries.Single(e => e.GetString("AppName") == "Cyberpunk 2077");
    Eq(selfTarget.Exe, cp.GetString("Exe"));
    Eq("play \"heroic://launch?appName=1423049311&runner=gog\"", cp.GetString("LaunchOptions"));
    uint cpId = ShortcutsFile.ShortIdOf(cp), w3Id = ShortcutsFile.ShortIdOf(sf.Entries.Single(e => e.GetString("AppName") == "The Witcher 3: Wild Hunt"));
    var coll = File.ReadAllText(user.CollectionsPath);
    var gogValue = JsonDocument.Parse(CollectionValue(coll, "GOG")).RootElement;
    Eq($"{Math.Min(cpId, w3Id)},{Math.Max(cpId, w3Id)}", string.Join(",", gogValue.GetProperty("added").EnumerateArray().Select(x => x.GetUInt32())));
    True(coll.Contains($"\"user-collections.{Collections.KeyFor("GOG")}\""), "the tool's own GOG collection");
    True(CollectionValue(coll, "Installed").Contains(w3Id.ToString()), "Witcher 3 (not installed) kept out of Installed");
    True(!CollectionValue(coll, "Installed").Contains(cpId.ToString()), "Cyberpunk 2077 (installed) in Installed");
    Eq(cpId, InstalledCollection.ShortcutsOf(steam, "gog:1423049311").Single().ShortcutId, "found again after an install from Steam");

    var shortcutsAfter = File.ReadAllBytes(user.ShortcutsPath);
    Eq(0, await Sync.RunAsync(heroic, steam, user, opts));
    True(File.ReadAllBytes(user.ShortcutsPath).AsSpan().SequenceEqual(shortcutsAfter), "second run: shortcuts unchanged");
    Eq(coll, File.ReadAllText(user.CollectionsPath), "second run: collections unchanged");
});

// ---------- the program's old name, HeroicSteamSync ----------
Test("Old name: settings and records are copied once; nothing is overwritten and the program isn't copied", () =>
{
    var root = Directory.CreateTempSubdirectory("slh-").FullName;
    string old = Path.Combine(root, "HeroicSteamSync"), now = Path.Combine(root, "SteamLibraryHub");
    True(!OldName.CopyState(old, now), "no old folder: nothing to do");
    Directory.CreateDirectory(Path.Combine(old, "backups", "1"));
    foreach (var f in new[] { "settings.json", "ea-library.json", "steam-appids.json", "last-sync.log", "HeroicSteamSync.exe", Path.Combine("backups", "1", "shortcuts.vdf") })
        File.WriteAllText(Path.Combine(old, f), "old");
    Directory.CreateDirectory(now);
    File.WriteAllText(Path.Combine(now, "steam-appids.json"), "new");
    True(OldName.CopyState(old, now), "copied");
    Eq("ea-library.json,settings.json,shortcuts.vdf,steam-appids.json", string.Join(",",
        Directory.GetFiles(now, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal)));
    Eq("new", File.ReadAllText(Path.Combine(now, "steam-appids.json")), "not overwritten");
    Eq(6, Directory.GetFiles(old, "*", SearchOption.AllDirectories).Length, "the old files stay");
    File.Delete(Path.Combine(now, "ea-library.json"));
    True(!OldName.CopyState(old, now) && !File.Exists(Path.Combine(now, "ea-library.json")), "only once");
});

Test("Collections: a game whose id changes keeps its place in every collection, yours included", () =>
{
    static string Entry(string key, string value) => $$"""["user-collections.{{key}}",{"key":"user-collections.{{key}}","timestamp":1,"value":{{JsonSerializer.Serialize(value)}},"version":"1"}]""";
    var fav = Entry("favorite", """{"id":"favorite","name":"Favorites","added":[5,10,20],"removed":[]}""");
    var hidden = Entry("hidden", """{"id":"hidden","name":"Hidden","added":[20,21],"removed":[10]}""");
    var other = Entry("uc-1", """{"id":"uc-1","name":"Other","added":[5],"removed":[]}""");
    var c = Collections.Parse($"[{fav},{hidden},{other}]", 99)!;
    c.RenameGames(new Dictionary<uint, uint> { [10] = 11, [20] = 21 });
    var json = c.ToJson();
    using var doc = JsonDocument.Parse(json);
    string Lists(int i)
    {
        using var v = JsonDocument.Parse(doc.RootElement[i][1].GetProperty("value").GetString()!);
        return v.RootElement.GetProperty("added").GetRawText() + v.RootElement.GetProperty("removed").GetRawText();
    }
    Eq("[5,11,21][]", Lists(0), "Favorites");
    Eq("[21][11]", Lists(1), "Hidden, without listing a game twice");
    Eq(1, doc.RootElement[2][1].GetProperty("timestamp").GetInt32(), "a collection without them isn't rewritten");
});

TestAsync("Old name: a sync moves every HeroicSteamSync.exe shortcut to this program, with its images and collections; the restore finds both", async () =>
{
    var root = Directory.CreateTempSubdirectory("slh-").FullName;
    var steamRoot = Path.Combine(root, "Steam");
    var user = new SteamUser("1", Path.Combine(steamRoot, "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    Directory.CreateDirectory(user.GridDir);
    string state = Path.Combine(root, "SteamLibraryHub"), oldState = Path.Combine(root, "HeroicSteamSync");
    var oldTarget = new ShortcutTarget("\"C:\\Tools\\HeroicSteamSync-0.10.0-win-x64.exe\"", "\"C:\\Tools\"", "play ");

    // Far Cry 3 is synced; Battlefield 4 comes from a launcher that isn't picked this time.
    var start = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    int yours = start.Entries.Count;
    start.Add(ShortcutsFile.NewEntry("Far Cry 3", oldTarget.Exe, oldTarget.StartDir, oldTarget.LaunchOptionsForUrl(LibraryGame.UbisoftUrl("46")), "", 0));
    uint bfOld = ShortcutIds.ShortId(oldTarget.Exe, "Battlefield 4"), fcOld = ShortcutIds.ShortId(oldTarget.Exe, "Far Cry 3");
    start.Add(ShortcutsFile.NewEntry("Battlefield 4", oldTarget.Exe, oldTarget.StartDir, oldTarget.LaunchOptionsForUrl(LibraryGame.EaUrl("OFB-EAST:1")),
        Path.Combine(user.GridDir, $"{bfOld}_icon.jpg"), 7));
    File.WriteAllBytes(user.ShortcutsPath, start.Serialize());
    File.WriteAllText(Path.Combine(user.GridDir, $"{bfOld}p.jpg"), "cover");
    File.WriteAllText(Path.Combine(user.GridDir, $"{bfOld}_icon.jpg"), "icon");
    var fav = JsonSerializer.Serialize($$"""{"id":"favorite","name":"Favorites","added":[{{bfOld}},{{fcOld}}],"removed":[]}""");
    File.WriteAllText(user.CollectionsPath, $$"""[["user-collections.favorite",{"key":"user-collections.favorite","timestamp":1,"value":{{fav}},"version":"1"}]]""");

    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    Directory.CreateDirectory(Path.Combine(root, "heroic", "store_cache"));
    File.WriteAllText(Path.Combine(root, "heroic", "store_cache", "legendary_library.json"), HeroicLibraryJson());
    var steam = new SteamInstall(steamRoot);
    Task<int> Sync1() => Sync.RunAsync(HeroicInstall.Locate(exe, Path.Combine(root, "heroic")), steam, user, new SyncOptions
    {
        Artwork = false, StoreNotes = false, Target = selfTarget, SteamRunning = () => false,
        Sources = new HashSet<GameSource> { GameSource.Ubisoft }, StateDir = state, BackupRoot = Path.Combine(state, "backups"),
        ScanLaunchers = (_, _) => new List<LibraryGame> { new(GameSource.Ubisoft, "46", "Far Cry 3", false, null, LibraryGame.UbisoftUrl("46")) },
    });
    Eq(0, await Sync1());

    var after = ShortcutsFile.Load(user.ShortcutsPath);
    Eq(yours + 2, after.Entries.Count, "no game twice");
    True(!after.Entries.Any(OldName.Runs), "nothing starts the old program any more");
    var bf = after.Entries.First(e => e.GetString("AppName") == "Battlefield 4");
    uint bfNew = ShortcutsFile.ShortIdOf(bf), fcNew = ShortcutsFile.ShortIdOf(after.Entries.First(e => e.GetString("AppName") == "Far Cry 3"));
    Eq(selfTarget.Exe, bf.GetString("Exe"));
    Eq(selfTarget.LaunchOptionsForUrl(LibraryGame.EaUrl("OFB-EAST:1")), bf.GetString("LaunchOptions"));
    Eq(ShortcutIds.ShortId(selfTarget.Exe, "Battlefield 4"), bfNew);
    True(File.Exists(Path.Combine(user.GridDir, $"{bfNew}p.jpg")) && File.Exists(bf.GetString("icon")), "cover and icon follow");
    True(CollectionValue(File.ReadAllText(user.CollectionsPath), "Favorites").Contains($"[{bfNew},{fcNew}]"), "still in your Favorites");

    var written = File.ReadAllBytes(user.ShortcutsPath);
    Eq(0, await Sync1());
    True(File.ReadAllBytes(user.ShortcutsPath).AsSpan().SequenceEqual(written), "a second sync changes nothing");

    // Restore: both folders are emptied, the programs stay, and an old shortcut is recognised.
    True(Restore.IsOurs(start.Entries.Last(), new HashSet<uint>(), null), "a shortcut of the old program is the tool's");
    Directory.CreateDirectory(oldState);
    File.WriteAllText(Path.Combine(oldState, "settings.json"), "{}");
    File.WriteAllText(Path.Combine(oldState, "HeroicSteamSync.exe"), "the old program");
    var docs = Path.Combine(root, "Documents");
    Eq(0, Restore.Run(steam, steam.Users(), new RestoreOptions
    {
        Yes = true, StateDir = state, OldStateDir = oldState, BackupDir = docs, SelfExe = null, SteamRunning = () => false,
    }, null));
    Eq(yours, ShortcutsFile.Load(user.ShortcutsPath).Entries.Count, "only your own shortcuts are left");
    Eq("HeroicSteamSync.exe", string.Join(",", Directory.GetFiles(oldState).Select(Path.GetFileName)));
    using var zip = System.IO.Compression.ZipFile.OpenRead(Directory.GetFiles(docs, "*.zip").Single());
    True(zip.GetEntry("HeroicSteamSync/settings.json") is not null, "the old settings are in the backup");
});

// ---------- Restore: remove everything the tool added ----------
Test("Restore: the tool's shortcuts are recognised; yours, BoilR's and Heroic's own are not", () =>
{
    var none = new HashSet<uint>();
    KvNode E(string name, string exe, string launchOptions) => ShortcutsFile.NewEntry(name, exe, "\"d\"", launchOptions, "", 0);
    True(Restore.IsOurs(E("Hades", selfTarget.Exe, selfTarget.LaunchOptionsFor("hades")), none, null), "Epic, through the tool");
    True(Restore.IsOurs(E("Far Cry 3", selfTarget.Exe, selfTarget.LaunchOptionsForUrl(LibraryGame.UbisoftUrl("46"))), none, null), "Ubisoft Connect");
    True(Restore.IsOurs(E("Battlefield 4", selfTarget.Exe, selfTarget.LaunchOptionsForUrl(LibraryGame.EaUrl("OFB-EAST:1"))), none, null), "EA app");
    var witcher = E("The Witcher 3", selfTarget.Exe, selfTarget.LaunchOptionsForUrl(LibraryGame.GogUrl("1207664643")));
    True(Restore.IsOurs(witcher, none, null), "GOG, through the tool");
    Eq("GOG", Restore.LauncherOf(witcher), "GOG games are listed with their launcher");
    True(Restore.IsOurs(E("Mario", "\"C:\\Tools\\SteamLibraryHub-0.8.3-win-x64.exe\"", "play \"emulator://snes/D:\\ROMs\\mario.sfc\""), none, null),
        "any game the program starts (a later source too), also with the release's file name");
    True(Restore.IsOurs(E("Hades", "\"C:\\Program Files\\dotnet\\dotnet.exe\"", "\"C:\\src\\SteamLibraryHub.dll\" play \"heroic://launch?appName=hades&runner=legendary\""), none, null), "dotnet + dll");
    True(Restore.IsOurs(E("Hades", "\"D:\\slh.exe\"", "play \"x\""), none, "D:\\slh.exe"), "the running program, renamed");
    var heroicOwn = E("Control", $"\"{HeroicExe}\"", HeroicInstall.LaunchOptionsFor("control"));
    True(!Restore.IsOurs(heroicOwn, none, null), "Heroic's own Add to Steam shortcut is Heroic's");
    True(Restore.IsOurs(heroicOwn, new HashSet<uint> { ShortcutsFile.ShortIdOf(heroicOwn) }, null), "...unless the tool synced it (--direct-heroic: it kept its images)");
    True(!Restore.IsOurs(E("Assassins Creed: Valhalla", $"\"{ValhallaDir}\\ACValhalla.exe\"", ""), none, null), "your own shortcut");
    True(!Restore.IsOurs(E("Far Cry 3", "\"C:\\Program Files (x86)\\Ubisoft\\Ubisoft Game Launcher\\upc.exe\"", "uplay://launch/46/0"), none, null), "BoilR's Ubisoft Connect shortcut");
    True(!Restore.IsOurs(E("Tool", "\"C:\\dotnet\\dotnet.exe\"", "other.dll"), none, null), "another dotnet program");
    Eq("Ubisoft Connect", Restore.LauncherOf(E("Far Cry 3", selfTarget.Exe, selfTarget.LaunchOptionsForUrl(LibraryGame.UbisoftUrl("46")))));
    Eq("Epic Games", Restore.LauncherOf(E("Hades", selfTarget.Exe, selfTarget.LaunchOptionsFor("hades"))));
});

Test("Collections: the restore deletes the tool's collections and their shelves, and takes its games out of yours", () =>
{
    var original = File.ReadAllText(Fixture("collections.json"));
    var c = Collections.Parse(original, 1800000000)!;
    c.SetOwnCollection("Epic Games", new uint[] { 3000000001u, 3000000002u });
    c.SetOwnDynamicCollection("Steam", new uint[] { 3000000001u, 3593710184u });
    foreach (var name in new[] { "Ubisoft", "EA", "GOG" }) c.FillCollection(name, new uint[] { 3000000002u });
    c.SetExclusions("Installed", new uint[] { 3000000002u }, new uint[] { 3000000002u }, dynamicOnly: true);
    var all = System.Text.Json.Nodes.JsonNode.Parse(c.ToJson())!.AsArray();
    all.Add((System.Text.Json.Nodes.JsonNode)System.Text.Json.Nodes.JsonNode.Parse(
        """["showcases.1800000000000",{"key":"showcases.1800000000000","timestamp":1800000000,"value":"{\"nShowcaseId\":1800000000000,\"strCollectionId\":\"heroicsync-RXBpYyBHYW1lcw\",\"eSortBy\":1}","version":"2400"}]""")!);
    // You hid one of the tool's games.
    var prepared = all.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
        .Replace("""\"name\":\"Hidden\",\"added\":[70,""", """\"name\":\"Hidden\",\"added\":[70,3000000001,""");
    True(CollectionValue(prepared, "Hidden").Contains("3000000001"), "fixture: a hidden game of the tool's");

    var r = Collections.Parse(prepared, 1800000100)!;
    True(r.OwnCollectionGames().SetEquals(new uint[] { 3000000001u, 3000000002u }), "the games in the tool's own collections");
    Eq("Epic Games,Steam,Ubisoft,EA,GOG", string.Join(",", r.DeleteAllOwn()), "every collection the tool made");
    Eq("Hidden,Installed", string.Join(",", r.ForgetGames(new HashSet<uint> { 3000000001u, 3000000002u }).Order(StringComparer.Ordinal)));
    var after = r.ToJson();
    True(CollectionEntry(after, "user-collections.heroicsync-RXBpYyBHYW1lcw").GetProperty("is_deleted").GetBoolean(), "Epic Games deleted, Steam's way");
    True(CollectionEntry(after, "user-collections.heroicsync-U3RlYW0").GetProperty("is_deleted").GetBoolean(), "Steam deleted");
    True(CollectionEntry(after, "showcases.1800000000000").GetProperty("is_deleted").GetBoolean(), "the shelf showing Epic Games deleted");

    using var a = JsonDocument.Parse(original);
    using var b = JsonDocument.Parse(after);
    var byKey = b.RootElement.EnumerateArray().ToDictionary(x => x[0].GetString()!, x => x[1]);
    foreach (var item in a.RootElement.EnumerateArray())
    {
        var key = item[0].GetString()!;
        if (key is "user-collections.hidden" or "user-collections.uc-CBfMs2jZAet6")
        {
            var was = JsonDocument.Parse(item[1].GetProperty("value").GetString()!).RootElement;
            var now = JsonDocument.Parse(byKey[key].GetProperty("value").GetString()!).RootElement;
            foreach (var list in new[] { "added", "removed" })
                Eq(was.GetProperty(list).GetRawText(), now.GetProperty(list).GetRawText(), $"{key} {list}: as it was");
            continue;
        }
        Eq(item[1].GetRawText(), byKey[key].GetRawText(), $"{key} untouched");
    }
    var again = Collections.Parse(after, 1800000200)!;
    again.DeleteAllOwn();
    again.ForgetGames(new HashSet<uint> { 3000000001u, 3000000002u });
    True(!again.Changed, "a second restore changes nothing");
});

Test("Steam notes: the restore removes only the tool's note", () =>
{
    const string mine = """{"notes":[{"id":"mine","title":"Tips","content":"[p]dive[/p]","ordinal":0}],"shortcut_name":"Fall Guys"}""";
    True(SteamNotes.Apply(mine, 1097150u, 1800000000, out var both, "Fall Guys") == SteamNotes.Result.Write, "fixture");
    Eq(SteamNotes.Removal.Rewrite, SteamNotes.RemoveOurNote(both!, out var back));
    Eq(mine, back, "your note stays, as it was");
    SteamNotes.Apply(null, 1145360u, 1800000000, out var onlyOurs, "Hades");
    Eq(SteamNotes.Removal.DeleteFile, SteamNotes.RemoveOurNote(onlyOurs!, out _), "only the tool's note: the file goes");
    Eq(SteamNotes.Removal.NoteNotThere, SteamNotes.RemoveOurNote(mine, out _), "your own notes file");
    Eq(SteamNotes.Removal.NoteNotThere, SteamNotes.RemoveOurNote("not json", out _), "unknown format: left alone");
});

Test("Start menu: every choice is listed, Enter syncs, R still starts the restore", () =>
{
    StartChoice Ask(string typed, out string shown)
    {
        var output = new StringWriter();
        var choice = Menu.AskStart(new StringReader(typed), output);
        shown = output.ToString();
        return choice;
    }
    Eq(StartChoice.Sync, Ask("\n", out var text), "Enter never removes anything");
    True(text.Contains("1. Sync my games") && text.Contains("2. Remove one launcher's games") && text.Contains("3. Undo everything") && text.Contains("4. Exit"), text);
    Eq(StartChoice.Sync, Ask("1\n", out _));
    Eq(StartChoice.RemoveLauncher, Ask("2\n", out _));
    Eq(StartChoice.RestoreAll, Ask("3\n", out _));
    Eq(StartChoice.RestoreAll, Ask("r\n", out _), "R, as before");
    Eq(StartChoice.Exit, Ask("4\n", out _));
    Eq(StartChoice.Exit, Ask("1 3\n4\n", out text), "a wrong answer: asked again");
    True(text.Contains("Please type 1, 2, 3 or 4"), text);
    Eq(StartChoice.Sync, Ask("", out _), "closed console");
});

Test("Remove menu: lists only launchers with games in Steam, with how many; Enter goes back", () =>
{
    var games = new Dictionary<GameSource, int> { [GameSource.Epic] = 12, [GameSource.EA] = 1, [GameSource.Emulator] = 3 };
    string Ask(string typed, out string shown)
    {
        var output = new StringWriter();
        var picked = Menu.AskRemove(games, new StringReader(typed), output);
        shown = output.ToString();
        return picked is null ? "back" : string.Join("+", picked.Order());
    }
    Eq("EA", Ask("1\n", out var text));
    True(text.Contains("1. EA app           1 game in Steam") && text.Contains("2. Epic Games       12 games in Steam") &&
         text.Contains("3. Emulator games   3 games in Steam") && !text.Contains("Ubisoft") && !text.Contains("GOG"), text);
    Eq("Epic+EA", Ask("1 2\n", out _), "several");
    Eq("Emulator", Ask("4\n0\nx\n3\n", out _), "wrong answers: asked again");
    Eq("back", Ask("\n", out _));
    Eq("back", Ask("", out _), "closed console");
    games.Clear();
    Eq("back", Ask("1\n", out text));
    True(text.Contains("nothing to remove"), text);
});

Test("Settings: with every launcher removed none comes back by itself, and Enter keeps it that way", () =>
{
    var dir = Directory.CreateTempSubdirectory("hss-").FullName;
    Eq(4, Settings.Load(dir).Sources.Count, "first run: all of them");
    new Settings { Sources = new() }.Save(dir);
    Eq(0, Settings.Load(dir).Sources.Count, "none");
    new Settings { Sources = new() { GameSource.Emulator } }.Save(dir);
    Eq("Emulator", string.Join("+", Settings.Load(dir).Sources), "only emulator games");
    File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"sources\":[\"unknown\"]}");
    Eq(4, Settings.Load(dir).Sources.Count, "unreadable names: all of them, as before");
    var output = new StringWriter();
    Eq(0, Menu.AskSources(new(), new StringReader("\n"), output).Count);
    True(output.ToString().Contains("[none]"), output.ToString());
});

TestAsync("Remove one launcher: only its games, collection, images and notes go, and the next sync leaves it out", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var steamRoot = Path.Combine(root, "Steam");
    var user = new SteamUser("1", Path.Combine(steamRoot, "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    var state = Path.Combine(root, "state");
    File.Copy(Fixture("shortcuts.vdf"), user.ShortcutsPath);
    File.Copy(Fixture("collections.json"), user.CollectionsPath);

    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(
        ("hades", "Hades", false, false, null), ("skull", "SKULL AND BONES", false, false, "UbisoftConnect")));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    var heroic = HeroicInstall.Locate(exe, heroicData);
    var lib = new List<LibraryGame>
    {
        new(GameSource.Ubisoft, "46", "Far Cry 3", false, null, LibraryGame.UbisoftUrl("46")),
        new(GameSource.EA, "OFB-EAST:1", "Battlefield 4", false, null, LibraryGame.EaUrl("OFB-EAST:1")),
        new(GameSource.EA, "OFB-EAST:2", "Dead Space", false, null, LibraryGame.EaUrl("OFB-EAST:2")),
    };
    var steam = new SteamInstall(steamRoot);
    new Settings { OneCopy = false, SteamApiKey = "KEY" }.Save(state);
    Task<int> SyncAgain() => Sync.RunAsync(heroic, steam, user, new SyncOptions
    {
        Artwork = false, StoreNotes = false, Target = selfTarget, SteamRunning = () => false, StateDir = state,
        BackupRoot = Path.Combine(state, "backups"), Sources = Settings.Load(state).Sources,
        ScanLaunchers = (s, _) => lib.Where(g => s.Contains(g.Source)).ToList(),
    });
    string Games() => string.Join(",", ShortcutsFile.Load(user.ShortcutsPath).Entries.Select(e => e.GetString("AppName")).Order(StringComparer.Ordinal));
    string Live() => string.Join(",", Collections.Parse(File.ReadAllText(user.CollectionsPath), 0)!.Names().Order(StringComparer.Ordinal));
    Eq(0, await SyncAgain());
    Eq("Assassins Creed: Valhalla,Battlefield 4,Dead Space,Far Cry 3,Hades,SKULL AND BONES", Games());
    var collectionsBefore = Live();

    var ids = ShortcutsFile.Load(user.ShortcutsPath).Entries.ToDictionary(e => e.GetString("AppName"), ShortcutsFile.ShortIdOf);
    Directory.CreateDirectory(user.GridDir);
    Directory.CreateDirectory(user.NotesDir);
    var art = ArtworkState.Load(state, "1");
    string NotesPath(string name) => Path.Combine(user.NotesDir, SteamNotes.FileName(name));
    foreach (var (name, id) in ids)
    {
        File.WriteAllText(Path.Combine(user.GridDir, $"{id}p.jpg"), name);
        art.Set($"{id}p", "AB", "https://example.com/tall.jpg");
        SteamNotes.Apply(null, 1u, 1800000000, out var note, name);
        File.WriteAllText(NotesPath(name), note);
    }
    art.Save();

    var runBy = Restore.EpicGamesRunElsewhere(heroic);
    RestoreOptions O(GameSource[]? sources, bool yes = true, bool dry = false) => new()
    {
        Sources = sources?.ToHashSet(), EpicRunBy = runBy, Yes = yes, DryRun = dry, StateDir = state, BackupDir = Path.Combine(state, "backups"),
        SelfExe = null, SteamRunning = () => false,
    };
    var counts = Restore.CountGames(steam.Users(), O(null));
    Eq("Epic 1, Ubisoft 2, EA 2", string.Join(", ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}")), "SKULL AND BONES goes with Ubisoft Connect, as in the sync");

    // Test run and No: nothing changes, the launcher stays on.
    Eq(0, Restore.Run(steam, steam.Users(), O(new[] { GameSource.EA }, dry: true), null));
    Eq(0, Restore.Run(steam, steam.Users(), O(new[] { GameSource.EA }, yes: false), new StringReader("\n")));
    Eq(1, Restore.Run(steam, steam.Users(), O(new[] { GameSource.EA }, yes: false), null), "nobody to ask");
    True(Games().Contains("Dead Space") && Settings.Load(state).AllSources, "nothing changed");

    Eq(0, Restore.Run(steam, steam.Users(), O(new[] { GameSource.EA }), null));
    Eq("Assassins Creed: Valhalla,Far Cry 3,Hades,SKULL AND BONES", Games(), "only the EA games left");
    Eq(string.Join(",", collectionsBefore.Split(',').Where(c => c != "EA")), Live(), "only the EA collection is deleted");
    foreach (var (name, id) in ids)
    {
        bool gone = name is "Battlefield 4" or "Dead Space";
        Eq(!gone, File.Exists(Path.Combine(user.GridDir, $"{id}p.jpg")), $"image of {name}");
        Eq(!gone, File.Exists(NotesPath(name)), $"note of {name}");
        Eq(!gone, ArtworkState.Load(state, "1").Get($"{id}p") is not null, $"image record of {name}");
        if (gone) True(!File.ReadAllText(user.CollectionsPath).Contains(id.ToString()), $"{name} is in no collection");
    }
    var after = Settings.Load(state);
    True(!after.Sources.Contains(GameSource.EA) && after.Sources.Count == 3 && after.SteamApiKey == "KEY", "EA is off, the other settings stay");
    using (var zip = System.IO.Compression.ZipFile.OpenRead(Directory.GetFiles(Path.Combine(state, "backups"), "*.zip").Single()))
    {
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        True(names.Contains("Steam/userdata/1/config/shortcuts.vdf") && names.Contains("SteamLibraryHub/settings.json") &&
             names.Contains("SteamLibraryHub/artwork-1.json") && names.Contains($"Steam/userdata/1/config/grid/{ids["Dead Space"]}p.jpg"), "backup of what changed");
        True(!names.Contains($"Steam/userdata/1/config/grid/{ids["Hades"]}p.jpg"), "and only that");
    }

    Eq(0, await SyncAgain());
    Eq("Assassins Creed: Valhalla,Far Cry 3,Hades,SKULL AND BONES", Games(), "the next sync doesn't bring EA back");
    True(!Live().Split(',').Contains("EA"), "nor its collection");

    // Epic: the game Ubisoft Connect runs stays, in the Epic Games collection. Then Ubisoft Connect takes it too.
    Eq(0, Restore.Run(steam, steam.Users(), O(new[] { GameSource.Epic }), null));
    Eq("Assassins Creed: Valhalla,Far Cry 3,SKULL AND BONES", Games());
    True(Live().Split(',').Contains("Epic Games"), "still has a game");
    Eq(0, Restore.Run(steam, steam.Users(), O(new[] { GameSource.Ubisoft }), null));
    Eq("Assassins Creed: Valhalla", Games(), "your own shortcut stays");
    True(!Live().Contains("Epic Games") && !Live().Contains("Ubisoft"), Live());
    Eq("Gog", string.Join("+", Settings.Load(state).Sources));

    // Picked again: the games are back.
    new Settings().Save(state);
    Eq(0, await SyncAgain());
    Eq("Assassins Creed: Valhalla,Battlefield 4,Dead Space,Far Cry 3,Hades,SKULL AND BONES", Games(), "back after picking them again");
    Eq(collectionsBefore, Live(), "with their collections");

    // Nothing in Steam: the launcher is still turned off.
    Eq(0, Restore.Run(steam, steam.Users(), O(new[] { GameSource.Gog }), null));
    True(!Settings.Load(state).Sources.Contains(GameSource.Gog), "GOG off");
});

TestAsync("Restore end to end: Steam is as before the first sync, your own things stay, one zip holds everything removed", async () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var steamRoot = Path.Combine(root, "Steam");
    var user = new SteamUser("1", Path.Combine(steamRoot, "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    var state = Path.Combine(root, "SteamLibraryHub");
    var docs = Path.Combine(root, "Documents");

    // Before the first sync: your Valhalla shortcut, and two made by Heroic's own "Add to Steam".
    string heroicQ = $"\"{HeroicExe}\"";
    var start = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    start.Add(ShortcutsFile.NewEntry("Alan Wake", heroicQ, "\"dir\"", HeroicInstall.LaunchOptionsFor("alanwake"), "", 0));
    start.Add(ShortcutsFile.NewEntry("Celeste", heroicQ, "\"dir\"", HeroicInstall.LaunchOptionsFor("celeste"), "", 0));
    File.WriteAllBytes(user.ShortcutsPath, start.Serialize());
    File.Copy(Fixture("collections.json"), user.CollectionsPath);
    var collectionsBefore = File.ReadAllText(user.CollectionsPath);

    // A sync of Epic (through Heroic), Ubisoft Connect and the EA app.
    var heroicData = Path.Combine(root, "heroic");
    Directory.CreateDirectory(Path.Combine(heroicData, "store_cache"));
    File.WriteAllText(Path.Combine(heroicData, "store_cache", "legendary_library.json"), HeroicLibraryJson(
        ("fallguys", "Fall Guys", false, false, null), ("hades", "Hades", false, false, null)));
    var exe = Path.Combine(root, "Heroic.exe"); File.WriteAllText(exe, "");
    var heroic = HeroicInstall.Locate(exe, heroicData);
    Directory.CreateDirectory(heroic.LegendaryConfigDir);
    File.WriteAllText(heroic.InstalledJsonPath, "{\"hades\": {\"app_name\": \"hades\", \"install_path\": \"C:\\\\Games\\\\Hades\", \"executable\": \"Hades.exe\"}}");
    var lib = new List<LibraryGame>
    {
        Ubi("13504", "Assassin's Creed Valhalla", ValhallaDir),
        new(GameSource.Ubisoft, "46", "Far Cry 3", false, null, LibraryGame.UbisoftUrl("46")),
        new(GameSource.EA, "OFB-EAST:1", "Battlefield 4", false, null, LibraryGame.EaUrl("OFB-EAST:1")),
    };
    var steam = new SteamInstall(steamRoot);
    Eq(0, await Sync.RunAsync(heroic, steam, user, new SyncOptions
    {
        Artwork = false, StoreNotes = false, Target = selfTarget, SteamRunning = () => false,
        StateDir = state, BackupRoot = Path.Combine(state, "backups"),
        ScanLaunchers = (s, _) => lib.Where(g => s.Contains(g.Source)).ToList(),
    }));
    var synced = ShortcutsFile.Load(user.ShortcutsPath);
    uint IdOf(string name) => ShortcutsFile.ShortIdOf(synced.Entries.First(e => e.GetString("AppName") == name));
    var ours = synced.Entries.Where(e => Restore.RunsTool(e.GetString("Exe"), "", null)).Select(e => e.GetString("AppName")).Order(StringComparer.Ordinal).ToList();
    Eq("Battlefield 4,Fall Guys,Far Cry 3,Hades", string.Join(",", ours), "the sync added four games");
    True(CollectionValue(File.ReadAllText(user.CollectionsPath), "Installed").Contains(IdOf("Fall Guys").ToString()), "and kept the not-installed ones out of Installed");

    // What syncs with images and notes leave besides: images (recorded), Steam's logo position, an interrupted
    // download, the image of a game pruned earlier (and its old exclusion in Installed), your own images and notes.
    const uint valhalla = 3593710184u, prunedEarlier = 4000000001u;
    uint celeste = IdOf("Celeste"); // Heroic's shortcut, taken over with --direct-heroic: the tool kept its images
    var art = ArtworkState.Load(state, "1");
    Directory.CreateDirectory(user.GridDir);
    void Img(string name) => File.WriteAllBytes(Path.Combine(user.GridDir, name), new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 });
    foreach (var id in ours.Select(IdOf).Append(celeste))
    {
        foreach (var slot in new[] { "p.jpg", ".jpg", "_hero.jpg", "_logo.png", "_icon.jpg" }) Img($"{id}{slot}");
        art.Set($"{id}p", "AB", "https://example.com/tall.jpg");
    }
    Img($"{IdOf("Hades")}.json");
    Img($"{IdOf("Hades")}_hero.jpg.tmp");
    Img($"{prunedEarlier}_hero.jpg");
    art.Set($"{prunedEarlier}_hero", "CD", "https://example.com/wide.jpg");
    art.Save();
    Img($"{valhalla}p.png");
    Img("1234567p.png");
    var old = Collections.Parse(File.ReadAllText(user.CollectionsPath), 1800000000)!;
    old.SetExclusions("Installed", new uint[] { prunedEarlier }, new uint[] { prunedEarlier }, dynamicOnly: true);
    File.WriteAllText(user.CollectionsPath, old.ToJson());

    Directory.CreateDirectory(user.NotesDir);
    string NotesPath(string name) => Path.Combine(user.NotesDir, SteamNotes.FileName(name));
    SteamNotes.Apply(null, 1145360u, 1800000000, out var hadesNotes, "Hades");
    File.WriteAllText(NotesPath("Hades"), hadesNotes);
    const string myNote = """{"notes":[{"id":"mine","title":"Tips","content":"[p]dive[/p]","ordinal":0}],"shortcut_name":"Fall Guys"}""";
    SteamNotes.Apply(myNote, 1097150u, 1800000000, out var fallNotes, "Fall Guys");
    File.WriteAllText(NotesPath("Fall Guys"), fallNotes);
    const string valhallaNote = """{"notes":[{"id":"x","title":"Mine","content":"[p]ok[/p]","ordinal":0}],"shortcut_name":"Assassins Creed: Valhalla"}""";
    File.WriteAllText(NotesPath("Assassins Creed: Valhalla"), valhallaNote);

    File.WriteAllText(Path.Combine(state, "settings.json"), "{\"sources\":[\"epic\"]}");
    File.WriteAllText(Path.Combine(state, "last-sync.log"), "log");
    File.WriteAllText(Path.Combine(state, "emulators.json"), "{}"); // a later source's file
    File.WriteAllText(Path.Combine(state, "SteamLibraryHub.exe"), "the program");
    Eq(1, Directory.GetDirectories(Path.Combine(state, "backups")).Length, "the sync made a backup");

    var beforeRestore = File.ReadAllBytes(user.ShortcutsPath);
    var o = new RestoreOptions { Yes = true, StateDir = state, BackupDir = docs, SelfExe = null, SteamRunning = () => false };
    Eq(0, Restore.Run(steam, steam.Users(), o, null));

    // Steam's game list: as before the first sync, without the Heroic shortcut the tool took over.
    var expected = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    expected.Add(ShortcutsFile.NewEntry("Alan Wake", heroicQ, "\"dir\"", HeroicInstall.LaunchOptionsFor("alanwake"), "", 0));
    True(File.ReadAllBytes(user.ShortcutsPath).AsSpan().SequenceEqual(expected.Serialize()), "shortcuts.vdf: your Valhalla and Heroic's own Alan Wake, byte for byte");

    // Collections: every entry of yours as before; the tool's are deleted, Steam's way.
    using (var a = JsonDocument.Parse(collectionsBefore))
    using (var b = JsonDocument.Parse(File.ReadAllText(user.CollectionsPath)))
    {
        var byKey = b.RootElement.EnumerateArray().ToDictionary(x => x[0].GetString()!, x => x[1]);
        foreach (var item in a.RootElement.EnumerateArray())
        {
            var key = item[0].GetString()!;
            if (key == "user-collections.uc-CBfMs2jZAet6") // Installed: the syncs changed its lists; they are back as they were
            {
                True(!byKey[key].TryGetProperty("is_deleted", out _), "your Installed collection stays");
                Eq("Installed", JsonDocument.Parse(byKey[key].GetProperty("value").GetString()!).RootElement.GetProperty("name").GetString());
                var was = JsonDocument.Parse(item[1].GetProperty("value").GetString()!).RootElement;
                var now = JsonDocument.Parse(byKey[key].GetProperty("value").GetString()!).RootElement;
                foreach (var list in new[] { "added", "removed", "filterSpec" })
                    Eq(was.GetProperty(list).GetRawText(), now.GetProperty(list).GetRawText(), $"Installed {list}");
                continue;
            }
            Eq(item[1].GetRawText(), byKey[key].GetRawText(), $"{key} untouched");
        }
        var added = byKey.Keys.Except(a.RootElement.EnumerateArray().Select(x => x[0].GetString()!)).ToList();
        Eq(4, added.Count, "Epic Games, Ubisoft, EA and Steam were made by the sync");
        True(added.All(k => k.StartsWith("user-collections.heroicsync-") && byKey[k].GetProperty("is_deleted").GetBoolean()), "and are deleted now");
    }

    Eq($"1234567p.png,{valhalla}p.png", string.Join(",", Directory.GetFiles(user.GridDir).Select(Path.GetFileName).Order(StringComparer.Ordinal)),
        "images: only yours stay");
    True(!File.Exists(NotesPath("Hades")), "a notes file with only the tool's note is deleted");
    Eq(myNote, File.ReadAllText(NotesPath("Fall Guys")), "your own note stays");
    Eq(valhallaNote, File.ReadAllText(NotesPath("Assassins Creed: Valhalla")), "your notes file is untouched");
    Eq("SteamLibraryHub.exe", string.Join(",", Directory.GetFileSystemEntries(state).Select(Path.GetFileName)), "the tool's folder: only the program is left");

    var zips = Directory.GetFiles(docs, "*.zip");
    Eq(1, zips.Length, "one backup");
    using (var zip = System.IO.Compression.ZipFile.OpenRead(zips[0]))
    {
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        True(names.Contains("How to undo.txt"), "instructions");
        True(names.Contains("SteamLibraryHub/settings.json") && names.Contains("SteamLibraryHub/artwork-1.json") &&
             names.Contains("SteamLibraryHub/emulators.json") && names.Any(n => n.StartsWith("SteamLibraryHub/backups/")), "the tool's files");
        True(!names.Contains("SteamLibraryHub/SteamLibraryHub.exe"), "not the program");
        True(names.Contains($"Steam/userdata/1/config/grid/{IdOf("Hades")}p.jpg") && !names.Contains($"Steam/userdata/1/config/grid/{valhalla}p.png"),
            "the images removed, not yours");
        True(names.Contains($"Steam/userdata/1/{SteamNotes.NotesAppFolder}/remote/{SteamNotes.FileName("Hades")}"), "the notes changed");
        using var vdf = zip.GetEntry("Steam/userdata/1/config/shortcuts.vdf")!.Open();
        var ms = new MemoryStream();
        vdf.CopyTo(ms);
        True(ms.ToArray().AsSpan().SequenceEqual(beforeRestore), "the game list as it was before the restore");
    }

    Eq(0, Restore.Run(steam, steam.Users(), o, null));
    Eq(1, Directory.GetFiles(docs, "*.zip").Length, "a second restore finds nothing and makes no backup");
});

Test("Restore: nothing changes on a test run, without --yes when nobody can answer, on No, or with Steam open and --no-restart-steam", () =>
{
    var root = Directory.CreateTempSubdirectory("hss-").FullName;
    var steamRoot = Path.Combine(root, "Steam");
    var user = new SteamUser("1", Path.Combine(steamRoot, "userdata", "1"));
    Directory.CreateDirectory(Path.Combine(user.ConfigDir, "cloudstorage"));
    var sf = ShortcutsFile.Load(Fixture("shortcuts.vdf"));
    sf.Add(ShortcutsFile.NewEntry("Hades", selfTarget.Exe, selfTarget.StartDir, selfTarget.LaunchOptionsFor("hades"), "", 0));
    File.WriteAllBytes(user.ShortcutsPath, sf.Serialize());
    File.Copy(Fixture("collections.json"), user.CollectionsPath);
    var state = Path.Combine(root, "state");
    Directory.CreateDirectory(state);
    File.WriteAllText(Path.Combine(state, "settings.json"), "{}");
    string Snapshot() => string.Join("\n", Directory.GetFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(f => f + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))));
    var before = Snapshot();
    var steam = new SteamInstall(steamRoot);
    RestoreOptions O(bool dry = false, bool yes = false, bool restart = true, bool running = false) => new()
    {
        DryRun = dry, Yes = yes, RestartSteam = restart, StateDir = state, BackupDir = Path.Combine(root, "docs"), SelfExe = null, SteamRunning = () => running,
    };
    Eq(0, Restore.Run(steam, steam.Users(), O(dry: true, yes: true), null)); Eq(before, Snapshot(), "test run");
    Eq(1, Restore.Run(steam, steam.Users(), O(), null)); Eq(before, Snapshot(), "nobody to ask and no --yes");
    Eq(0, Restore.Run(steam, steam.Users(), O(), new StringReader("n\n"))); Eq(before, Snapshot(), "answered no");
    Eq(0, Restore.Run(steam, steam.Users(), O(), new StringReader("\n"))); Eq(before, Snapshot(), "Enter means no");
    Eq(2, Restore.Run(steam, steam.Users(), O(yes: true, restart: false, running: true), null)); Eq(before, Snapshot(), "Steam open");
    Eq(0, Restore.Run(steam, steam.Users(), O(), new StringReader("y\n")));
    Eq(1, ShortcutsFile.Load(user.ShortcutsPath).Entries.Count, "yes: done");
    True(!Directory.Exists(state), "the tool's folder is gone when nothing else is in it");
});

// ---------- run ----------
int failed = 0;
foreach (var (name, body) in tests)
{
    var savedOut = Console.Out;
    Console.SetOut(TextWriter.Null);
    try { await body(); Console.SetOut(savedOut); Console.WriteLine($"PASS  {name}"); }
    catch (Exception ex) { Console.SetOut(savedOut); failed++; Console.WriteLine($"FAIL  {name}\n      {ex.Message}"); }
}
Console.WriteLine(failed == 0 ? $"\nAll {tests.Count} tests passed." : $"\n{failed} of {tests.Count} tests failed.");
return failed == 0 ? 0 : 1;

static byte[] EntryBytes(KvNode entry)
{
    var root = KvNode.Map("");
    string key = entry.Key;
    entry.Key = "x"; // compare content, not the list position key
    root.Children.Add(entry);
    var bytes = BinaryVdf.Serialize(root);
    entry.Key = key;
    return bytes;
}
static string WriteTemp(byte[] bytes) { var p = Path.GetTempFileName(); File.WriteAllBytes(p, bytes); return p; }

/// <summary>Answers with a small JPEG for the known addresses, and with <see cref="Status"/> for the others.</summary>
sealed class FakeImages(params string[] known) : HttpMessageHandler
{
    public int Asked;
    public System.Net.HttpStatusCode Status = System.Net.HttpStatusCode.NotFound;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Interlocked.Increment(ref Asked);
        return Task.FromResult(known.Contains(request.RequestUri!.ToString())
            ? new HttpResponseMessage { Content = new ByteArrayContent(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }) }
            : new HttpResponseMessage(Status));
    }
}

/// <summary>Answers SteamGridDB's API: "Super Mario World" is known (with every kind of image), other titles aren't.</summary>
sealed class FakeSteamGridDb(string images) : HttpMessageHandler
{
    public int Asked;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Interlocked.Increment(ref Asked);
        if (request.Headers.Authorization?.ToString() != "Bearer key") return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized));
        var url = request.RequestUri!.AbsoluteUri;
        string body;
        if (url.Contains("/search/autocomplete/"))
            body = url.Contains("Super%20Mario%20World") ? """{"success":true,"data":[{"id":42,"name":"Super Mario World"}]}""" : """{"success":true,"data":[]}""";
        else
        {
            var kind = url.Contains("/icons/") ? "icon.png" : url.Contains("/logos/") ? "logo.png" : url.Contains("/heroes/") ? "hero.jpg"
                : url.Contains("600x900") ? "tall.jpg" : "wide.jpg";
            body = $$"""{"success":true,"data":[{"id":1,"url":"{{images}}/{{kind}}"}]}""";
        }
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
    }
}
