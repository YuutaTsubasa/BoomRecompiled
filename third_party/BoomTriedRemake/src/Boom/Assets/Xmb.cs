using System.Buffers.Binary;
using System.Text;
using System.Numerics;

namespace Boom.Remake.Assets;

internal sealed record XmbValue(uint Key, string? Text, string Hex);
internal sealed record XmbNode(uint Kind, XmbValue[] Attributes, XmbNode[] Children)
{
    public string? Text(string name) => Attributes.FirstOrDefault(a => a.Key == Xmb.Hash(name))?.Text;
    public IEnumerable<XmbNode> Descendants() => Children.SelectMany(c => c.Descendants().Prepend(c));
}

internal static class Xmb
{
    private sealed record Node(uint Kind, (uint Key, int Address)[] Attributes, Node[] Children);
    private const int FORMAT = 4, PLATFORM = 8, LENGTH = 12, ROOT_COUNT = 16, ROOTS = 20;
    private const int PARENT = 8, COUNTS = 12, CHILDREN = 16, ATTRIBUTES = 20;
    private const int WORD = sizeof(int), SHORT = sizeof(ushort), ATTRIBUTE_BYTES = WORD * 2;
    private const int HASH_FACTOR = 31, DEPTH_LIMIT = 256, ALIGN = 4, ONE = 1;
    private static readonly byte[] MAGIC = "XMLB"u8.ToArray(), HARDWARE = "N3DS"u8.ToArray();

    public static uint Hash(string name) => name.Aggregate(default(uint), (value, c) => unchecked(value * HASH_FACTOR + char.ToUpperInvariant(c)));

    public static (Vector3 Min, Vector3 Max) BodyBounds(DiscAsset asset, string name)
    {
        const uint CENTER = 0x1b89d5f3, SIZE = 0x6428e109;
        const float HALF = 0.5f;
        const int Y = sizeof(float), Z = Y + Y;
        var body = Read(asset).SelectMany(n => n.Descendants()).Single(n => n.Text("Name") == name && n.Attributes.Any(a => a.Key == SIZE));
        Vector3 Vector(uint key) => new(Number(body, key), Number(body, key, Y), Number(body, key, Z));
        var center = Vector(CENTER);
        var half = Vector(SIZE) * HALF;
        return (center - half, center + half);
    }

    public static float Number(XmbNode node, uint key, int offset = default)
    {
        const int MAX_SCRIPT_INTEGER = 10000;
        var bytes = Convert.FromHexString(node.Attributes.Single(a => a.Key == key).Hex).AsSpan(offset);
        var integer = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        return integer is >= -MAX_SCRIPT_INTEGER and <= MAX_SCRIPT_INTEGER ? integer : BinaryPrimitives.ReadSingleLittleEndian(bytes);
    }

    public static XmbNode[] Read(DiscAsset asset)
    {
        using var source = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(source);
        return Read(source.GetBuffer().AsMemory(default, checked((int)source.Length)));
    }

    public static XmbNode[] Read(ReadOnlyMemory<byte> data)
    {
        if (!data.Span.StartsWith(MAGIC) || !data.Span[PLATFORM..].StartsWith(HARDWARE) || Address(WORD) != FORMAT
            || Address(LENGTH) != (data.Length + ALIGN - ONE) / ALIGN * ALIGN)
            throw new InvalidDataException("Unsupported XMLB document");
        var starts = new SortedSet<int> { data.Length };
        var visited = new HashSet<int>();
        var roots = Enumerable.Range(default, Address(ROOT_COUNT)).Select(i => Parse(Address(ROOTS + i * WORD), default, default)).ToArray();
        var extents = starts.Zip(starts.Skip(ONE)).ToDictionary(pair => pair.First, pair => pair.Second - pair.First);
        return Array.ConvertAll(roots, ConvertNode);

        int Address(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.Span[offset..]);
        uint Key(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.Span[offset..]);
        int Count(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.Span[offset..]);

        Node Parse(int at, int parent, int depth)
        {
            if (depth > DEPTH_LIMIT || at < ROOTS || at > data.Length - ATTRIBUTES - WORD || !visited.Add(at) || Address(at + PARENT) != parent)
                throw new InvalidDataException("Invalid XMLB node reference");
            starts.Add(at);
            var children = Address(at + CHILDREN);
            var attributes = Address(at + ATTRIBUTES);
            var nc = Count(at + COUNTS);
            var na = Count(at + COUNTS + SHORT);
            if (children < default(int) || children > data.Length - nc * WORD || attributes < default(int) || attributes > data.Length - na * ATTRIBUTE_BYTES)
                throw new InvalidDataException("Invalid XMLB node table");
            if (na != default)
                starts.Add(attributes);
            if (nc != default)
                starts.Add(children);
            var attrs = Enumerable.Range(default, na).Select(i =>
            {
                var slot = attributes + i * ATTRIBUTE_BYTES;
                var address = Address(slot + WORD);
                if (address < ROOTS || address >= data.Length)
                    throw new InvalidDataException("Invalid XMLB value reference");
                starts.Add(address);
                return (Key(slot), address);
            }).ToArray();
            return new(Key(at), attrs, Enumerable.Range(default, nc).Select(i => Parse(Address(children + i * WORD), at, depth + ONE)).ToArray());
        }

        XmbNode ConvertNode(Node node) => new(node.Kind, Array.ConvertAll(node.Attributes, a =>
        {
            var bytes = data.Span.Slice(a.Address, extents[a.Address]);
            string? text = null;
            if (bytes.Length > WORD)
            {
                var value = bytes[WORD..];
                var end = value.IndexOf((byte)default);
                if (end > default(int))
                {
                    var candidate = Encoding.UTF8.GetString(value[..end]);
                    if (Hash(candidate) == Key(a.Address))
                        text = candidate;
                }
            }
            return new XmbValue(a.Key, text, Convert.ToHexString(bytes));
        }), Array.ConvertAll(node.Children, ConvertNode));
    }
}
