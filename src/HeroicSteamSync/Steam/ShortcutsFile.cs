using HeroicSteamSync.Vdf;

namespace HeroicSteamSync.Steam;

/// <summary>A user's shortcuts.vdf, loaded into the generic VDF tree so unknown fields survive a rewrite.</summary>
public sealed class ShortcutsFile
{
    public KvNode Root { get; }
    public KvNode List { get; }

    private ShortcutsFile(KvNode root, KvNode list) { Root = root; List = list; }

    public IReadOnlyList<KvNode> Entries => List.Children;

    public static ShortcutsFile Load(string path)
    {
        if (!File.Exists(path)) return CreateEmpty();
        var root = BinaryVdf.Parse(File.ReadAllBytes(path));
        var list = root.Get("shortcuts");
        if (list is null || list.Type != KvType.Map)
            throw new InvalidDataException($"{path} has no \"shortcuts\" section; refusing to touch it.");
        return new ShortcutsFile(root, list);
    }

    public static ShortcutsFile CreateEmpty()
    {
        var root = KvNode.Map("");
        var list = KvNode.Map("shortcuts");
        root.Children.Add(list);
        return new ShortcutsFile(root, list);
    }

    public void Add(KvNode entry)
    {
        List.Children.Add(entry);
        Renumber();
    }

    public void Remove(KvNode entry)
    {
        List.Children.Remove(entry);
        Renumber();
    }

    /// <summary>Steam keys entries "0", "1", ... in order.</summary>
    private void Renumber()
    {
        for (int i = 0; i < List.Children.Count; i++) List.Children[i].Key = i.ToString();
    }

    public byte[] Serialize() => BinaryVdf.Serialize(Root);

    /// <summary>Builds an entry with the fields and order Steam itself writes.</summary>
    public static KvNode NewEntry(string appName, string exe, string startDir, string launchOptions,
        string icon, int lastPlayTime)
    {
        var e = KvNode.Map("0");
        e.Children.Add(KvNode.Int("appid", ShortcutIds.VdfAppId(exe, appName)));
        e.Children.Add(KvNode.Str("AppName", appName));
        e.Children.Add(KvNode.Str("Exe", exe));
        e.Children.Add(KvNode.Str("StartDir", startDir));
        e.Children.Add(KvNode.Str("icon", icon));
        e.Children.Add(KvNode.Str("ShortcutPath", ""));
        e.Children.Add(KvNode.Str("LaunchOptions", launchOptions));
        e.Children.Add(KvNode.Int("IsHidden", 0));
        e.Children.Add(KvNode.Int("AllowDesktopConfig", 1));
        e.Children.Add(KvNode.Int("AllowOverlay", 1));
        e.Children.Add(KvNode.Int("OpenVR", 0));
        e.Children.Add(KvNode.Int("Devkit", 0));
        e.Children.Add(KvNode.Str("DevkitGameID", ""));
        e.Children.Add(KvNode.Int("DevkitOverrideAppID", 0));
        e.Children.Add(KvNode.Int("LastPlayTime", lastPlayTime));
        e.Children.Add(KvNode.Str("FlatpakAppID", ""));
        e.Children.Add(KvNode.Str("sortas", ""));
        e.Children.Add(KvNode.Map("tags"));
        return e;
    }

    /// <summary>Points an existing entry somewhere else; its id follows the new Exe, as Steam's own scheme requires.</summary>
    public static void Retarget(KvNode entry, string exe, string startDir, string launchOptions)
    {
        Set(entry, "Exe", exe);
        Set(entry, "StartDir", startDir);
        Set(entry, "LaunchOptions", launchOptions);
        var appid = entry.Get("appid");
        int id = ShortcutIds.VdfAppId(exe, entry.GetString("AppName"));
        if (appid is not null) appid.NumberValue = id;
        else entry.Children.Insert(0, KvNode.Int("appid", id));
    }

    private static void Set(KvNode entry, string key, string value)
    {
        var node = entry.Get(key);
        if (node is not null && node.Type == KvType.String) node.StringValue = value;
        else entry.Children.Add(KvNode.Str(key, value));
    }

    /// <summary>The unsigned id Steam uses for this entry's images and collections.</summary>
    public static uint ShortIdOf(KvNode entry)
    {
        var stored = entry.Get("appid");
        if (stored is not null && stored.NumberValue != 0) return ShortcutIds.FromVdf(stored.NumberValue);
        return ShortcutIds.ShortId(entry.GetString("Exe"), entry.GetString("AppName"));
    }
}
