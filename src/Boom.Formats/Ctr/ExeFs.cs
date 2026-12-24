using System.Buffers.Binary;
using System.Text;

namespace Boom.Formats.Ctr;

public sealed class ExeFs
{
    private const int HEADER_START = 0;
    private const int HEADER_SIZE = 0x200;
    private readonly SubStream _stream;
    public IReadOnlyDictionary<string, (uint Offset, uint Size)> Files { get; }

    public ExeFs(SubStream stream)
    {
        _stream = stream;
        const int entryCount = 10;
        const int entrySize = 16;
        const int nameSize = 8;
        const int offsetField = 8;
        const int sizeField = 12;
        const char terminator = '\0';
        var header = new byte[HEADER_SIZE];
        stream.Position = HEADER_START;
        stream.ReadExactly(header);
        var files = new Dictionary<string, (uint, uint)>();
        Enumerable.Range(0, entryCount).ToList().ForEach(index =>
        {
            var entry = header.AsSpan(index * entrySize, entrySize);
            var name = Encoding.ASCII.GetString(entry[..nameSize]).TrimEnd(terminator);
            if (name.Length == 0) return;

            files[name] = (BinaryPrimitives.ReadUInt32LittleEndian(entry[offsetField..]),
                BinaryPrimitives.ReadUInt32LittleEndian(entry[sizeField..]));
        });
        Files = files;
    }

    public byte[] Read(string name)
    {
        var (off, size) = Files[name];
        var data = new byte[size];
        _stream.Position = HEADER_SIZE + off;
        _stream.ReadExactly(data);
        return data;
    }
}
