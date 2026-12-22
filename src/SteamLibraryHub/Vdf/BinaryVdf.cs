using System.Text;

namespace SteamLibraryHub.Vdf;

/// <summary>Value types used by Steam's binary KeyValues (shortcuts.vdf).</summary>
public enum KvType : byte
{
    Map = 0x00,
    String = 0x01,
    Int32 = 0x02,
    Float32 = 0x03,
    UInt64 = 0x07,
    End = 0x08,
    Int64 = 0x0A,
}

/// <summary>
/// One key/value node. Maps keep their children in file order, so a read followed by a
/// write gives back the same bytes, and fields this tool does not know about are kept.
/// </summary>
public sealed class KvNode
{
    public string Key { get; set; }
    public KvType Type { get; }
    public string? StringValue { get; set; }
    public long NumberValue { get; set; }
    public float FloatValue { get; set; }
    public List<KvNode> Children { get; } = new();

    private KvNode(string key, KvType type) { Key = key; Type = type; }

    public static KvNode Map(string key) => new(key, KvType.Map);
    public static KvNode Str(string key, string value) => new(key, KvType.String) { StringValue = value };
    public static KvNode Int(string key, int value) => new(key, KvType.Int32) { NumberValue = value };
    internal static KvNode Raw(string key, KvType type) => new(key, type);

    /// <summary>Child lookup; Steam's own key casing varies (AppName/appname), so match case-insensitively.</summary>
    public KvNode? Get(string key) =>
        Children.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));

    public string GetString(string key) => Get(key)?.StringValue ?? "";
}

/// <summary>Reader/writer for Steam's binary VDF. Port of the format handled by BoilR's steam_shortcuts_util.</summary>
public static class BinaryVdf
{
    public static KvNode Parse(byte[] data)
    {
        var root = KvNode.Map("");
        int pos = 0;
        ReadMapBody(data, ref pos, root, isRoot: true);
        return root;
    }

    private static void ReadMapBody(byte[] data, ref int pos, KvNode map, bool isRoot)
    {
        while (true)
        {
            if (pos >= data.Length)
            {
                if (isRoot) return; // tolerate a missing final terminator at end of file
                throw new InvalidDataException("Unexpected end of file inside a map.");
            }
            var type = (KvType)data[pos++];
            if (type == KvType.End) return;

            string key = ReadCString(data, ref pos);
            KvNode node;
            switch (type)
            {
                case KvType.Map:
                    node = KvNode.Map(key);
                    ReadMapBody(data, ref pos, node, isRoot: false);
                    break;
                case KvType.String:
                    node = KvNode.Str(key, ReadCString(data, ref pos));
                    break;
                case KvType.Int32:
                    Need(data, pos, 4);
                    node = KvNode.Raw(key, type);
                    node.NumberValue = BitConverter.ToInt32(data, pos); pos += 4;
                    break;
                case KvType.Float32:
                    Need(data, pos, 4);
                    node = KvNode.Raw(key, type);
                    node.FloatValue = BitConverter.ToSingle(data, pos); pos += 4;
                    break;
                case KvType.UInt64:
                case KvType.Int64:
                    Need(data, pos, 8);
                    node = KvNode.Raw(key, type);
                    node.NumberValue = BitConverter.ToInt64(data, pos); pos += 8;
                    break;
                default:
                    // Refuse to guess: writing back a file we did not fully understand could corrupt it.
                    throw new InvalidDataException($"Unsupported VDF value type 0x{(byte)type:X2} at offset {pos - 1}.");
            }
            map.Children.Add(node);
        }
    }

    private static void Need(byte[] data, int pos, int count)
    {
        if (pos + count > data.Length) throw new InvalidDataException("Unexpected end of file inside a value.");
    }

    private static string ReadCString(byte[] data, ref int pos)
    {
        int start = pos;
        while (pos < data.Length && data[pos] != 0) pos++;
        if (pos >= data.Length) throw new InvalidDataException("Unterminated string.");
        string s = Encoding.UTF8.GetString(data, start, pos - start);
        pos++; // skip NUL
        return s;
    }

    public static byte[] Serialize(KvNode root)
    {
        using var ms = new MemoryStream();
        foreach (var child in root.Children) WriteNode(ms, child);
        ms.WriteByte((byte)KvType.End);
        return ms.ToArray();
    }

    private static void WriteNode(Stream s, KvNode node)
    {
        s.WriteByte((byte)node.Type);
        WriteCString(s, node.Key);
        switch (node.Type)
        {
            case KvType.Map:
                foreach (var c in node.Children) WriteNode(s, c);
                s.WriteByte((byte)KvType.End);
                break;
            case KvType.String:
                WriteCString(s, node.StringValue ?? "");
                break;
            case KvType.Int32:
                s.Write(BitConverter.GetBytes((int)node.NumberValue));
                break;
            case KvType.Float32:
                s.Write(BitConverter.GetBytes(node.FloatValue));
                break;
            case KvType.UInt64:
            case KvType.Int64:
                s.Write(BitConverter.GetBytes(node.NumberValue));
                break;
            default:
                throw new InvalidOperationException($"Cannot write VDF type {node.Type}.");
        }
    }

    private static void WriteCString(Stream s, string value)
    {
        s.Write(Encoding.UTF8.GetBytes(value));
        s.WriteByte(0);
    }
}
