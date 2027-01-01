using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Boom.Formats.Wiiu;

internal sealed class WuaIndex(byte[] names, byte[] nodes, long capacity)
{
    private readonly record struct Section(long Start, long Size)
    {
        internal long End => Start + Size;

        internal byte[] Read(Stream input, int limit, int stride)
        {
            if (Size <= 0 || Size > limit || Size % stride != 0) throw new InvalidDataException(BAD_SECTION);

            var buffer = new byte[(int)Size];
            input.Position = Start;
            input.ReadExactly(buffer);
            return buffer;
        }
    }

    private const int FOOTER_BYTES = 144, TOTAL = 128, VERSION = 136, MAGIC = 140;
    private const int WUA_VERSION = 0x61bf3a01, WUA_MAGIC = 0x169f52d6;
    private const int SECTION_BYTES = 16, DATA = 0, RECORDS = 16, NAMES = 32, TREE = 48, META_DIRECTORY = 64, META = 80;
    private const int RECORD_BYTES = 40, BLOCKS = 16, NODE_BYTES = 16, ROOT = 0;
    private const int OFFSET_BYTES = sizeof(long), LENGTH_BYTES = sizeof(ushort), NAME_STRIDE = sizeof(byte), START = 0;
    private const long END_MARKER = 1L;
    private const int MIB = 1024 * 1024, MAX_RECORDS = 5 * MIB, MAX_TREE = 4 * MIB, MAX_NAMES = 16 * MIB;
    private const int MAX_PATH = 4096, MAX_PATHS = 32 * MIB, MAX_DEPTH = 128, CP1252 = 1252;
    private const uint FILE_FLAG = 0x80000000;
    private const string BAD_FOOTER = "WUA footer missing. Check the file or re-export.";
    private const string BAD_VERSION = "Unsupported WUA version. Re-export with Cemu.";
    private const string BAD_LENGTH = "WUA size mismatch. Check the file copy.";
    private const string BAD_SECTION = "Invalid WUA section. Re-export the archive.";
    private const string BAD_OFFSETS = "Invalid WUA block table. Re-export the archive.";
    private const string BAD_TREE = "Invalid WUA directory. Re-export the archive.";
    private const string BAD_RANGE = "Invalid WUA file range. Check the file copy.";
    private const string NAME_OFFSET = "WUA name offset is out of range. Check the export.";
    private const string NAME_LENGTH = "WUA name length is incomplete. Check the export.";
    private const string EMPTY_NAME = "WUA contains an empty name. Check the export.";
    private const string SHORT_NAME = "WUA contains a truncated name. Check the export.";
    private const string LONG_PATH = "A WUA path exceeds the length limit.";
    private const string TOTAL_PATHS = "Combined WUA paths exceed the total length limit.";
    private const string DOT_NAME = "WUA contains a dot entry (. or ..).";
    private const string CONTROL_NAME = "WUA name contains a control character.";
    private const string SEPARATOR_NAME = "WUA name contains a path separator.";
    private const string COLON_NAME = "WUA name contains a colon.";
    private const string DUPLICATE_PATH = "WUA contains a duplicate path involving a directory.";
    private const string CONFLICT = "WUA contains conflicting file ranges for one path.";
    private const string CASE_CONFLICT = "Two WUA paths differ only in case.";
    private const string PATH_SEPARATOR = "/", DOT = ".", PARENT = "..", SEPARATORS = "/\\";
    private const char COLON = ':';
    private static readonly Encoding NAME_ENCODING = CodePagesEncodingProvider.Instance.GetEncoding(CP1252)!;
    private readonly Dictionary<string, (string Path, Section? Range)> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool[] _seen = new bool[nodes.Length / NODE_BYTES];
    private readonly List<FstFile> _files = [];
    private int _remaining = MAX_PATHS;
    private int _remainingChildren = nodes.Length / NODE_BYTES - 1;

    internal static long Capacity(long[] offsets) => (offsets.Length - END_MARKER) * WuaArchive.BLOCK_BYTES;

    internal static (long[], IReadOnlyList<FstFile>) Load(Stream input)
    {
        var end = input.Length - FOOTER_BYTES;
        if (end <= 0) throw new InvalidDataException(BAD_FOOTER);

        Span<byte> footer = stackalloc byte[FOOTER_BYTES];
        input.Position = end;
        input.ReadExactly(footer);
        if (ReadInt32BigEndian(footer[MAGIC..]) != WUA_MAGIC) throw new InvalidDataException(BAD_FOOTER);

        if (ReadInt32BigEndian(footer[VERSION..]) != WUA_VERSION) throw new InvalidDataException(BAD_VERSION);

        if (ReadInt64BigEndian(footer[TOTAL..]) != input.Length) throw new InvalidDataException(BAD_LENGTH);

        var data = _Section(footer, DATA, START, end);
        var records = _Section(footer, RECORDS, data.End, end);
        var names = _Section(footer, NAMES, records.End, end);
        var nodes = _Section(footer, TREE, names.End, end);
        var metaDirectory = _Section(footer, META_DIRECTORY, nodes.End, end);
        _Section(footer, META, metaDirectory.End, end);
        var offsets = _Offsets(records.Read(input, MAX_RECORDS, RECORD_BYTES), data);
        var index = new WuaIndex(names.Read(input, MAX_NAMES, NAME_STRIDE), nodes.Read(input, MAX_TREE, NODE_BYTES),
            Capacity(offsets));
        index._Visit(ROOT, string.Empty, ROOT);
        if (index._seen.Contains(false)) throw new InvalidDataException(BAD_TREE);

        return (offsets, index._files.AsReadOnly());
    }

    private static Section _Section(ReadOnlySpan<byte> footer, int field, long previousEnd, long end)
    {
        var pair = footer.Slice(field, SECTION_BYTES);
        var start = ReadInt64BigEndian(pair);
        var size = ReadInt64BigEndian(pair[OFFSET_BYTES..]);
        if (size < 0 || start < 0 || start > end - size || size > 0 && start < previousEnd)
            throw new InvalidDataException(BAD_SECTION);

        return new Section(size == 0 ? previousEnd : start, size);
    }

    private static long[] _Offsets(byte[] table, Section data)
    {
        var count = table.Length / RECORD_BYTES * BLOCKS;
        var offsets = new long[count + 1];
        var used = START;
        var end = Enumerable.Range(START, count).Aggregate(data.Start, (next, block) =>
        {
            var row = block / BLOCKS * RECORD_BYTES;
            var index = block % BLOCKS;
            if (index == START && (next >= data.End || ReadInt64BigEndian(table.AsSpan(row)) != next - data.Start))
                throw new InvalidDataException(BAD_OFFSETS);

            if (next == data.End) return next;

            var field = row + OFFSET_BYTES + index * LENGTH_BYTES;
            var size = ReadUInt16BigEndian(table.AsSpan(field)) + 1;
            if (size > data.End - next) throw new InvalidDataException(BAD_OFFSETS);

            offsets[used++] = next;
            return next + size;
        });
        if (end != data.End) throw new InvalidDataException(BAD_OFFSETS);

        offsets[used++] = end;
        return used == offsets.Length ? offsets : offsets[..used];
    }

    private void _Visit(int index, string parent, int depth)
    {
        const int startOrOffset = 4, countOrSize = 8, sizeHigh = 12, offsetHigh = 14;
        const long highUnit = 0x100000000L;
        const int section = 0, flags = 0;
        if (_seen[index] || depth > MAX_DEPTH) throw new InvalidDataException(BAD_TREE);

        _seen[index] = true;
        var node = nodes.AsSpan(index * NODE_BYTES, NODE_BYTES);
        var field = ReadUInt32BigEndian(node);
        if (index == ROOT && field != int.MaxValue) throw new InvalidDataException(BAD_TREE);

        var path = index == ROOT ? parent : _Path(parent, (int)BitHelper.Without(field, FILE_FLAG));
        var first = ReadUInt32BigEndian(node[startOrOffset..]);
        var second = ReadUInt32BigEndian(node[countOrSize..]);
        if (BitHelper.HasFlag(field, FILE_FLAG))
        {
            var offset = ReadUInt16BigEndian(node[offsetHigh..]) * highUnit + first;
            var size = ReadUInt16BigEndian(node[sizeHigh..]) * highUnit + second;
            if (offset > capacity - size) throw new InvalidDataException(BAD_RANGE);

            if (_Register(path, new Section(offset, size))) _files.Add(new FstFile(path, offset, size, section, flags));
            return;
        }

        if ((long)first + second > _seen.Length || second > _remainingChildren) throw new InvalidDataException(BAD_TREE);

        if (index != ROOT) _Register(path, null);
        _remainingChildren -= (int)second;
        Enumerable.Range((int)first, (int)second).ToList().ForEach(child => _Visit(child, path, depth + 1));
    }

    private static void _ValidateName(string name)
    {
        if (name is DOT or PARENT) throw new InvalidDataException(DOT_NAME);

        if (name.Any(char.IsControl)) throw new InvalidDataException(CONTROL_NAME);

        if (name.AsSpan().ContainsAny(SEPARATORS)) throw new InvalidDataException(SEPARATOR_NAME);

        if (name.Contains(COLON)) throw new InvalidDataException(COLON_NAME);
    }

    private string _Path(string parent, int offset)
    {
        const int extended = 128;
        if (offset >= names.Length) throw new InvalidDataException(NAME_OFFSET);

        var prefix = names[offset++];
        var length = prefix % extended;
        if (prefix >= extended)
        {
            if (offset >= names.Length) throw new InvalidDataException(NAME_LENGTH);

            length += names[offset++] * extended;
        }

        if (length == 0) throw new InvalidDataException(EMPTY_NAME);

        if (offset > names.Length - length) throw new InvalidDataException(SHORT_NAME);

        var pathLength = parent.Length + PATH_SEPARATOR.Length + length;
        if (pathLength > MAX_PATH) throw new InvalidDataException(LONG_PATH);

        if (pathLength > _remaining) throw new InvalidDataException(TOTAL_PATHS);

        _remaining -= pathLength;
        var name = NAME_ENCODING.GetString(names, offset, length);
        _ValidateName(name);
        return parent + PATH_SEPARATOR + name;
    }

    private bool _Register(string path, Section? range)
    {
        if (_paths.TryAdd(path, (path, range))) return true;

        var existing = _paths[path];
        if (existing.Path != path) throw new InvalidDataException(CASE_CONFLICT);

        if (existing.Range is not { } first || range is not { } next) throw new InvalidDataException(DUPLICATE_PATH);

        if (first.Size != next.Size || first.Size != 0 && first.Start != next.Start)
            throw new InvalidDataException(CONFLICT);

        return false;
    }
}
