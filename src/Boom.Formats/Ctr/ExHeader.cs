using System.Buffers.Binary;
using System.Text;

namespace Boom.Formats.Ctr;

public readonly record struct CodeSegment(uint Address, uint Pages, uint Size);

public sealed class ExHeader
{
    public byte[] Raw { get; }
    public string Title { get; }
    public bool CodeCompressed { get; }
    public CodeSegment Text { get; }
    public CodeSegment ReadOnly { get; }
    public CodeSegment Data { get; }
    public uint StackSize { get; }
    public uint BssSize { get; }
    public ulong[] Dependencies { get; }
    public string[] ServiceAccess { get; }

    public ExHeader(byte[] raw)
    {
        const int titleSize = 8, flags = 0xD;
        const uint compressed = 1;
        const int text = 0x10, stackSize = 0x1C, readOnly = 0x20, data = 0x30, bssSize = 0x3C;
        const int dependencyTable = 0x40, dependencyCount = 48, idSize = 8;
        const int serviceTable = 0x250, serviceCount = 34, serviceSize = 8;
        const char terminator = '\0';
        Raw = raw;
        var s = raw.AsSpan();
        Title = Encoding.ASCII.GetString(s[..titleSize]).TrimEnd(terminator);
        CodeCompressed = BitHelper.HasFlag(raw[flags], compressed);
        Text = _Segment(s[text..]);
        StackSize = BinaryPrimitives.ReadUInt32LittleEndian(s[stackSize..]);
        ReadOnly = _Segment(s[readOnly..]);
        Data = _Segment(s[data..]);
        BssSize = BinaryPrimitives.ReadUInt32LittleEndian(s[bssSize..]);
        Dependencies = Enumerable.Range(0, dependencyCount)
            .Select(i => BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan(dependencyTable + i * idSize)))
            .Where(id => id != 0).ToArray();
        ServiceAccess = Enumerable.Range(0, serviceCount)
            .Select(i => Encoding.ASCII.GetString(raw, serviceTable + i * serviceSize, serviceSize).TrimEnd(terminator))
            .Where(name => name.Length > 0).ToArray();
    }

    private static CodeSegment _Segment(ReadOnlySpan<byte> segment)
    {
        const int pages = 4, size = 8;
        return new CodeSegment(
            BinaryPrimitives.ReadUInt32LittleEndian(segment),
            BinaryPrimitives.ReadUInt32LittleEndian(segment[pages..]),
            BinaryPrimitives.ReadUInt32LittleEndian(segment[size..]));
    }
}
