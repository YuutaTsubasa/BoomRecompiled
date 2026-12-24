using System.Buffers.Binary;

namespace Boom.Formats.Wiiu;

public sealed class Fst
{
    private const int HEADER_BYTES = 0x20, SECTION_BYTES = 0x20, ENTRY_BYTES = 0x10;
    private const int SECTION_COUNT = 8, ROOT_END = 8, FIRST_CHILD = 1;

    public WudPartition Partition { get; }
    public uint HeaderSize { get; }
    public uint OffsetFactor { get; }
    public FstSection[] Sections { get; }
    public IReadOnlyList<FstFile> Files { get; }

    private static int _SectionCount(byte[] fst) => (int)BinaryPrimitives.ReadUInt32BigEndian(fst.AsSpan(SECTION_COUNT));

    private static int _EntriesStart(byte[] fst) => HEADER_BYTES + _SectionCount(fst) * SECTION_BYTES;

    private static int _EntryCount(byte[] fst) =>
        (int)BinaryPrimitives.ReadUInt32BigEndian(fst.AsSpan(_EntriesStart(fst) + ROOT_END));

    internal static int NamesStart(byte[] fst) => _EntriesStart(fst) + _EntryCount(fst) * ENTRY_BYTES;

    public Fst(WudPartition partition, uint headerSize, byte[] fst)
    {
        const int scale = 4;
        Partition = partition;
        HeaderSize = headerSize;
        OffsetFactor = BinaryPrimitives.ReadUInt32BigEndian(fst.AsSpan(scale));
        Sections = Enumerable.Range(0, _SectionCount(fst)).Select(i => _Section(fst, i)).ToArray();
        Files = _ReadFiles(fst);
    }

    private static FstSection _Section(byte[] fst, int index)
    {
        const int size = 4, owner = 8, hashType = 0x14;
        var section = fst.AsSpan(HEADER_BYTES + index * SECTION_BYTES, SECTION_BYTES);
        return new FstSection(
            (long)BinaryPrimitives.ReadUInt32BigEndian(section) * WudDisc.SectorSize,
            (long)BinaryPrimitives.ReadUInt32BigEndian(section[size..]) * WudDisc.SectorSize,
            BinaryPrimitives.ReadUInt64BigEndian(section[owner..]),
            section[hashType]);
    }

    private List<FstFile> _ReadFiles(byte[] fst)
    {
        const int position = 4, sizeOrEnd = 8, flagsField = 12, sectionField = 14;
        const uint directory = 1, byteOffset = 4;
        const string separator = "/";
        var entries = _EntriesStart(fst);
        var names = NamesStart(fst);
        var files = new List<FstFile>();
        var parents = new Stack<(int End, string Path)>();
        var count = _EntryCount(fst);
        if (count <= FIRST_CHILD) return files;

        Enumerable.Range(FIRST_CHILD, count - FIRST_CHILD).Aggregate(string.Empty, (path, index) =>
        {
            var parent = Enumerable.Range(0, parents.Count)
                .TakeWhile(_ => index >= parents.Peek().End)
                .Aggregate(path, (_, _) => parents.Pop().Path);
            var entry = fst.AsSpan(entries + index * ENTRY_BYTES, ENTRY_BYTES);
            var name = BitHelper.Low24(BinaryPrimitives.ReadUInt32BigEndian(entry));
            var fullPath = parent + separator + Rpl.CString(fst, (uint)(names + name));
            var size = BinaryPrimitives.ReadUInt32BigEndian(entry[sizeOrEnd..]);
            if (BitHelper.HasFlag(entry[0], directory))
            {
                parents.Push(((int)size, parent));
                return fullPath;
            }

            var flags = BinaryPrimitives.ReadUInt16BigEndian(entry[flagsField..]);
            var section = BinaryPrimitives.ReadUInt16BigEndian(entry[sectionField..]);
            var raw = BinaryPrimitives.ReadUInt32BigEndian(entry[position..]);
            var offset = BitHelper.HasFlag(flags, byteOffset) ? raw : (long)raw * OffsetFactor;
            files.Add(new FstFile(fullPath, offset, size, section, flags));
            return parent;
        });
        return files;
    }
}
