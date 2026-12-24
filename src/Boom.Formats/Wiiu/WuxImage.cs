using System.Buffers.Binary;

namespace Boom.Formats.Wiiu;

public sealed class WuxImage : IDisposable
{
    private const uint WUX_MAGIC = 0x30585557, WUX_VERSION = 0x1099D02E;
    private const long ENCRYPTED_START = 0x18000;
    private const int HEADER_BYTES = 0x20, INDEX_BYTES = 4;
    private const string INCOMPLETE_IMAGE = "Incomplete WUX image.";
    public static uint Magic0 => WUX_MAGIC;
    public static uint Magic1 => WUX_VERSION;
    public static long EncryptedStart => ENCRYPTED_START;

    private readonly FileStream _file;
    private readonly uint[] _sectorIndex;
    private readonly long _dataStart;

    public uint SectorSize { get; }
    public long UncompressedSize { get; }
    public int SectorCount => _sectorIndex.Length;
    public int UniqueSectorCount { get; }

    public WuxImage(string path)
    {
        const int bufferSize = 65536, version = 4, sectorSize = 8, totalBytes = 0x10;
        const int minSector = 0x800, maxSector = 0x100000;
        const long maxDiscSize = 0x800000000L;
        _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize);
        try
        {
            Span<byte> header = stackalloc byte[HEADER_BYTES];
            _file.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Magic0 ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[version..]) != Magic1)
                throw new InvalidDataException("Not a WUX image.");

            SectorSize = BinaryPrimitives.ReadUInt32LittleEndian(header[sectorSize..]);
            UncompressedSize = (long)BinaryPrimitives.ReadUInt64LittleEndian(header[totalBytes..]);

            if (SectorSize is < minSector or > maxSector || !uint.IsPow2(SectorSize) ||
                UncompressedSize is <= ENCRYPTED_START or > maxDiscSize)
                throw new InvalidDataException("Invalid WUX geometry.");

            var count = (int)((UncompressedSize + SectorSize - 1) / SectorSize);
            _dataStart = (HEADER_BYTES + (long)count * INDEX_BYTES + SectorSize - 1) / SectorSize * SectorSize;
            var available = (_file.Length - _dataStart) / SectorSize;
            if (available <= 0) throw new InvalidDataException(INCOMPLETE_IMAGE);

            var raw = new byte[count * INDEX_BYTES];
            _file.ReadExactly(raw);
            _sectorIndex = Enumerable.Range(0, count)
                .Select(index => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(index * INDEX_BYTES)))
                .ToArray();
            if (_sectorIndex.Any(sector => sector >= available)) throw new InvalidDataException(INCOMPLETE_IMAGE);

            UniqueSectorCount = _sectorIndex.ToHashSet().Count;
        }
        catch
        {
            _file.Dispose();
            throw;
        }
    }

    public void Read(long offset, Span<byte> destination)
    {
        lock (_file) _ReadLocked(offset, destination);
    }

    private void _ReadLocked(long offset, Span<byte> destination)
    {
        if (destination.IsEmpty) return;

        var sector = (int)(offset / SectorSize);
        var inSector = (int)(offset % SectorSize);
        var split = BlockRange.Split(offset, destination.Length, (int)SectorSize);
        if (split > 0)
        {
            _ReadLocked(offset, destination[..split]);
            _ReadLocked(offset + split, destination[split..]);
            return;
        }

        _file.Position = _dataStart + (long)_sectorIndex[sector] * SectorSize + inSector;
        _file.ReadExactly(destination);
    }

    public string ReadProductCode()
    {
        const int productBytes = 0x16, start = 0;
        const char terminator = '\0';
        Span<byte> buf = stackalloc byte[productBytes];
        Read(start, buf);
        return System.Text.Encoding.ASCII.GetString(buf).TrimEnd(terminator);
    }

    public byte[]? TryDecryptPartitionTable(ReadOnlySpan<byte> discKey)
    {
        const uint tableMagic = 0xCCA6E67B;
        const int ivSize = 16;
        var block = new byte[WudDisc.SectorSize];
        Read(EncryptedStart, block);
        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = discKey.ToArray();
        var plain = aes.DecryptCbc(block, new byte[ivSize], System.Security.Cryptography.PaddingMode.None);
        return BinaryPrimitives.ReadUInt32BigEndian(plain) == tableMagic ? plain : null;
    }

    public void Dispose() => _file.Dispose();
}
