using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Boom.Formats.Wiiu;

public readonly record struct RplSection(int Index, string Name, uint Type, uint Flags, uint Address, uint Size, uint Link, uint Info, byte[] Data);

public readonly record struct RplSymbol(string Name, uint Value, uint Size, byte Info, int Section);

public sealed class Rpl
{
    private readonly record struct SectionHeader(uint Name, uint Type, uint Flags, uint Address, uint Offset,
        uint Size, uint Link, uint Info);

    public const uint SHT_RPL_EXPORTS = 0x80000001;
    public const uint SHT_RPL_IMPORTS = 0x80000002;
    public const uint SHF_RPL_ZLIB = 0x08000000;
    internal const uint PROGBITS = 1, SYMTAB = 2, RELA = 4, NOBITS = 8;
    internal const int SYMBOL_BYTES = 16, SYMBOL_VALUE = 4;

    public static uint ShtRplExports => SHT_RPL_EXPORTS;
    public static uint ShtRplImports => SHT_RPL_IMPORTS;
    public static uint ShfRplZlib => SHF_RPL_ZLIB;
    public uint Entry { get; }
    public IReadOnlyList<RplSection> Sections { get; }

    public Rpl(byte[] file)
    {
        const uint elfMagic = 0x7F454C46;
        const int elfClass = 4, elf32 = 1, encoding = 5, bigEndian = 2;
        const int entry = 0x18, sectionTable = 0x20, stride = 0x2E, count = 0x30, strings = 0x32;
        var s = file.AsSpan();
        if (BinaryPrimitives.ReadUInt32BigEndian(s) != elfMagic || s[elfClass] != elf32 || s[encoding] != bigEndian)
            throw new InvalidDataException("Not a big-endian ELF32 file.");

        Entry = BinaryPrimitives.ReadUInt32BigEndian(s[entry..]);
        var table = BinaryPrimitives.ReadUInt32BigEndian(s[sectionTable..]);
        var entrySize = BinaryPrimitives.ReadUInt16BigEndian(s[stride..]);
        var sectionCount = BinaryPrimitives.ReadUInt16BigEndian(s[count..]);
        var stringTable = BinaryPrimitives.ReadUInt16BigEndian(s[strings..]);
        var headers = Enumerable.Range(0, sectionCount)
            .Select(i => _ReadHeader(file, (int)(table + i * entrySize))).ToArray();
        var data = headers.Select(h => _ReadData(file, h)).ToArray();
        var names = data[stringTable];
        Sections = headers.Select((h, i) => new RplSection(i, CString(names, h.Name), h.Type,
            BitHelper.Without(h.Flags, SHF_RPL_ZLIB), h.Address, (uint)data[i].Length, h.Link, h.Info, data[i])).ToArray();
    }

    private static SectionHeader _ReadHeader(byte[] file, int start)
    {
        const int name = 0, type = 4, flags = 8, address = 12, offset = 16, size = 20, link = 24, info = 28;
        uint Field(int index) => BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(start + index));
        return new SectionHeader(Field(name), Field(type), Field(flags), Field(address), Field(offset),
            Field(size), Field(link), Field(info));
    }

    private static byte[] _ReadData(byte[] file, SectionHeader h)
    {
        const int sizePrefix = 4;
        if (h.Type == NOBITS) return new byte[h.Size];

        if (h.Size == 0 || h.Offset == 0) return [];

        var span = file.AsSpan((int)h.Offset, (int)h.Size);
        if (!BitHelper.HasFlag(h.Flags, SHF_RPL_ZLIB)) return span.ToArray();

        var output = new byte[BinaryPrimitives.ReadUInt32BigEndian(span)];
        using var payload = new MemoryStream(file, (int)h.Offset + sizePrefix, (int)h.Size - sizePrefix);
        using var z = new ZLibStream(payload, CompressionMode.Decompress);
        z.ReadExactly(output);
        return output;
    }

    public static string CString(byte[] table, uint offset)
    {
        const byte terminator = 0;
        var end = Array.IndexOf(table, terminator, (int)offset);
        return Encoding.ASCII.GetString(table, (int)offset, end - (int)offset);
    }

    public IEnumerable<RplSymbol> Symbols() =>
        Sections.Where(x => x.Type == SYMTAB).SelectMany(_Symbols);

    private IEnumerable<RplSymbol> _Symbols(RplSection symbols)
    {
        const int size = 8, info = 12, section = 14;
        var strings = Sections[(int)symbols.Link].Data;
        return Enumerable.Range(0, symbols.Data.Length / SYMBOL_BYTES).Select(index =>
        {
            var entry = symbols.Data.AsSpan(index * SYMBOL_BYTES);
            return new RplSymbol(
                CString(strings, BinaryPrimitives.ReadUInt32BigEndian(entry)),
                BinaryPrimitives.ReadUInt32BigEndian(entry[SYMBOL_VALUE..]),
                BinaryPrimitives.ReadUInt32BigEndian(entry[size..]),
                entry[info],
                BinaryPrimitives.ReadUInt16BigEndian(entry[section..]));
        });
    }
}
