using System.Buffers.Binary;

namespace Boom.Formats.Ctr;

public sealed class Ncsd : IDisposable
{
    private const int MEDIA_UNIT = 0x200;
    public static int MediaUnit => MEDIA_UNIT;
    private readonly FileStream _file;

    public ulong MediaId { get; }
    public (long Offset, long Size)[] Partitions { get; }

    public Ncsd(string path)
    {
        const int bufferSize = 65536, signature = 0x100, idOffset = 0x108;
        const uint ncsdMagic = 0x4453434E;
        const int table = 0x120, entryBytes = 8, sizeField = 4, count = 8;
        _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize);
        try
        {
            var header = new byte[MEDIA_UNIT];
            _file.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(signature)) != ncsdMagic)
                throw new InvalidDataException("Not an NCSD image.");

            MediaId = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(idOffset));
            Partitions = Enumerable.Range(0, count).Select(index =>
            {
                var entry = header.AsSpan(table + index * entryBytes);
                var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry);
                var size = BinaryPrimitives.ReadUInt32LittleEndian(entry[sizeField..]);
                return ((long)offset * MEDIA_UNIT, (long)size * MEDIA_UNIT);
            }).ToArray();
        }
        catch
        {
            _file.Dispose();
            throw;
        }
    }

    public Ncch OpenPartition(int index)
    {
        var (off, size) = Partitions[index];
        if (size == 0) throw new ArgumentException($"Partition {index} is empty.");

        return new Ncch(new SubStream(_file, off, size));
    }

    public void Dispose() => _file.Dispose();
}
