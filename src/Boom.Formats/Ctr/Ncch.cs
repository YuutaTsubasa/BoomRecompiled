using System.Buffers.Binary;
using System.Text;

namespace Boom.Formats.Ctr;

public sealed class Ncch
{
    private readonly SubStream _stream;
    private const int HEADER_BYTES = 0x200;

    public long ContentSize { get; }
    public ulong ProgramId { get; }
    public string ProductCode { get; }
    public bool NoCrypto { get; }
    public long ExeFsOffset { get; }
    public long ExeFsSize { get; }
    public long RomFsOffset { get; }
    public long RomFsSize { get; }
    public int ExHeaderSize { get; }

    public Ncch(SubStream stream)
    {
        const int start = 0, signature = 0x100, size = 0x104, program = 0x118, product = 0x150, productLength = 0x10;
        const int exHeaderSize = 0x180, flags = 0x18F;
        const int exeOffset = 0x1A0, exeSize = 0x1A4, romOffset = 0x1B0, romSize = 0x1B4;
        const uint ncchMagic = 0x4843434E, plain = 0x04;
        const char terminator = '\0';
        _stream = stream;
        stream.Position = start;
        var header = new byte[HEADER_BYTES];
        stream.ReadExactly(header);
        uint Field(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(offset));
        long MediaBytes(int offset) => (long)Field(offset) * Ncsd.MediaUnit;

        if (Field(signature) != ncchMagic)
            throw new InvalidDataException("Not an NCCH partition.");

        ContentSize = MediaBytes(size);
        ProgramId = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(program));
        ProductCode = Encoding.ASCII.GetString(header, product, productLength).TrimEnd(terminator);
        ExHeaderSize = (int)Field(exHeaderSize);
        NoCrypto = BitHelper.HasFlag(header[flags], plain);
        ExeFsOffset = MediaBytes(exeOffset);
        ExeFsSize = MediaBytes(exeSize);
        RomFsOffset = MediaBytes(romOffset);
        RomFsSize = MediaBytes(romSize);
    }

    private void _RequirePlain()
    {
        if (!NoCrypto) throw new NotSupportedException("Encrypted NCCH; use a decrypted image.");
    }

    public ExHeader ReadExHeader()
    {
        _RequirePlain();
        const int exHeaderBytes = 0x800;
        var data = new byte[exHeaderBytes];
        _stream.Position = HEADER_BYTES;
        _stream.ReadExactly(data);
        return new ExHeader(data);
    }

    public ExeFs OpenExeFs()
    {
        _RequirePlain();
        return new ExeFs(_stream.Slice(ExeFsOffset, ExeFsSize));
    }

    public RomFs OpenRomFs() => OpenRomFs(null);

    public RomFs OpenRomFs(IReadOnlyDictionary<string, string>? replacements)
    {
        _RequirePlain();
        return new RomFs(_stream.Slice(RomFsOffset, RomFsSize), replacements);
    }
}
