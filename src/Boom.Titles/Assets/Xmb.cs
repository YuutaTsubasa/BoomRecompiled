using System.Buffers.Binary;
using System.Text;

namespace Boom.Titles.Assets;

internal readonly record struct XmbValue(uint Key, string? Text);
internal readonly record struct XmbNode(uint Kind, XmbValue[] Attributes, XmbNode[] Children)
{
    public string? Text(string name) => Attributes.FirstOrDefault(a => a.Key == Xmb.Hash(name)).Text;
    public IEnumerable<XmbNode> Descendants() => Children.SelectMany(c => c.Descendants().Prepend(c));
}

internal static class Xmb
{
    private sealed class Document(ReadOnlyMemory<byte> data)
    {
        private readonly SortedSet<int> _starts = [data.Length];
        private readonly HashSet<int> _visited = [];
        private Dictionary<int, int> _extents = [];

        public XmbNode[] Read()
        {
            if (!data.Span.StartsWith(MAGIC) || !data.Span[PLATFORM..].StartsWith(HARDWARE) || _Address(WORD) != FORMAT
                || _Address(LENGTH) != (data.Length + ALIGN - STEP) / ALIGN * ALIGN)
                throw new InvalidDataException("Unsupported XMLB document");

            var roots = Enumerable.Range(FIRST_INDEX, _Address(ROOT_COUNT)).Select(i => _Parse(_Address(ROOTS + i * WORD), FIRST_INDEX, FIRST_INDEX)).ToArray();
            _extents = _starts.Zip(_starts.Skip(STEP)).ToDictionary(pair => pair.First, pair => pair.Second - pair.First);
            return Array.ConvertAll(roots, _ConvertNode);
        }

        private int _Address(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.Span[offset..]);
        private uint _Key(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.Span[offset..]);
        private int _Count(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.Span[offset..]);


        private Node _Parse(int at, int parent, int depth)
        {
            if (depth > DEPTH_LIMIT || at < ROOTS || at > data.Length - ATTRIBUTES - WORD || !_visited.Add(at) || _Address(at + PARENT) != parent)
                throw new InvalidDataException("Invalid XMLB node reference");

            _starts.Add(at);
            var children = _Address(at + CHILDREN);
            var attributes = _Address(at + ATTRIBUTES);
            var nc = _Count(at + COUNTS);
            var na = _Count(at + COUNTS + SHORT);
            if (children < START || children > data.Length - nc * WORD || attributes < START || attributes > data.Length - na * ATTRIBUTE_BYTES)
                throw new InvalidDataException("Invalid XMLB node table");

            if (na != FIRST_INDEX)
                _starts.Add(attributes);
            if (nc != FIRST_INDEX)
                _starts.Add(children);
            var attrs = Enumerable.Range(FIRST_INDEX, na).Select(i =>
            {
                var slot = attributes + i * ATTRIBUTE_BYTES;
                var address = _Address(slot + WORD);
                if (address < ROOTS || address >= data.Length)
                    throw new InvalidDataException("Invalid XMLB value reference");

                _starts.Add(address);
                return (_Key(slot), address);
            }).ToArray();
            return new(_Key(at), attrs, Enumerable.Range(FIRST_INDEX, nc).Select(i => _Parse(_Address(children + i * WORD), at, depth + STEP)).ToArray());
        }

        private XmbNode _ConvertNode(Node node) =>
            new(node.Kind, Array.ConvertAll(node.Attributes, a => new XmbValue(a.Key, _Text(a.Address))),
                Array.ConvertAll(node.Children, _ConvertNode));

        private string? _Text(int address)
        {
            var bytes = data.Span.Slice(address, _extents[address]);
            if (bytes.Length <= WORD) return null;

            var value = bytes[WORD..];
            var end = value.IndexOf(TERMINATOR);
            if (end <= START) return null;

            var candidate = Encoding.UTF8.GetString(value[..end]);
            return Hash(candidate) == _Key(address) ? candidate : null;
        }
    }

    private readonly record struct Node(uint Kind, (uint Key, int Address)[] Attributes, Node[] Children);
    private const uint HASH_SEED = 0;
    private const int FIRST_INDEX = 0;
    private const int START = 0;
    private const byte TERMINATOR = 0;
    private const int FORMAT = 4, PLATFORM = 8, LENGTH = 12, ROOT_COUNT = 16, ROOTS = 20;
    private const int PARENT = 8, COUNTS = 12, CHILDREN = 16, ATTRIBUTES = 20;
    private const int WORD = sizeof(int), SHORT = sizeof(ushort), ATTRIBUTE_BYTES = WORD * 2;
    private const int HASH_FACTOR = 31, DEPTH_LIMIT = 256, ALIGN = 4, STEP = 1;
    private static readonly byte[] MAGIC = "XMLB"u8.ToArray(), HARDWARE = "N3DS"u8.ToArray();

    public static uint Hash(string name) => name.Aggregate(HASH_SEED, (value, c) => unchecked(value * HASH_FACTOR + char.ToUpperInvariant(c)));

    public static XmbNode[] Read(DiscAsset asset)
    {
        using var source = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(source);
        return new Document(source.GetBuffer().AsMemory(FIRST_INDEX, checked((int)source.Length))).Read();
    }
}
