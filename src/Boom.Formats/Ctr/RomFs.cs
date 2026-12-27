using System.Buffers.Binary;
using System.Text;

namespace Boom.Formats.Ctr;

public readonly record struct RomFsFile(string Path, long Offset, long Size);

public sealed class RomFs
{
    private readonly SubStream _stream;
    private readonly long _level3;
    private readonly long _fileData;
    public IReadOnlyList<RomFsFile> Files { get; }

    public SubStream Level3 => _stream.Slice(_level3, _stream.Length - _level3);

    public RomFs(SubStream stream) : this(stream, null) { }

    public RomFs(SubStream stream, IReadOnlyDictionary<string, string>? replacements)
    {
        _stream = stream;
        const int ivfcBytes = 0x60, masterSizeField = 0x08, exponentField = 0x4C;
        const uint ivfcMagic = 0x43465649;
        const int headerBytes = 0x28, directories = 0x0C, directoriesSize = 0x10;
        const int files = 0x1C, filesSize = 0x20, content = 0x24;
        const int start = 0;
        const uint root = 0;
        var ivfc = new byte[ivfcBytes];
        stream.Position = start;
        stream.ReadExactly(ivfc);
        if (BinaryPrimitives.ReadUInt32LittleEndian(ivfc) != ivfcMagic)
            throw new InvalidDataException("Not an IVFC RomFS.");

        var masterHashSize = BinaryPrimitives.ReadUInt32LittleEndian(ivfc.AsSpan(masterSizeField));
        var level3BlockLog2 = (int)BinaryPrimitives.ReadUInt32LittleEndian(ivfc.AsSpan(exponentField));
        var block = BitHelper.BlockSize(level3BlockLog2);
        _level3 = (ivfcBytes + masterHashSize + block - 1) / block * block;

        var header = new byte[headerBytes];
        stream.Position = _level3;
        stream.ReadExactly(header);
        uint U(int o) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(o));
        var dirMeta = _ReadBlock(U(directories), U(directoriesSize));
        var fileMeta = _ReadBlock(U(files), U(filesSize));
        _fileData = _level3 + U(content);

        var overlay = replacements is { Count: > 0 }
            ? new RomFsOverlay(stream, _level3 + U(files), fileMeta, _fileData, replacements)
            : null;
        Files = _Walk(dirMeta, fileMeta, root, string.Empty, overlay).ToArray();
        if (overlay is not null) _stream = new SubStream(overlay, start, overlay.Length);
    }

    private byte[] _ReadBlock(uint offset, uint size)
    {
        var data = new byte[size];
        _stream.Position = _level3 + offset;
        _stream.ReadExactly(data);
        return data;
    }

    private const int NEXT_SIBLING = 0x04;
    private const string PATH_SEPARATOR = "/";

    private static uint _Field(byte[] table, uint node, int field) =>
        BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan((int)node + field));

    private static IEnumerable<uint> _Siblings(byte[] table, uint first)
    {
        const uint end = uint.MaxValue;
        var current = first;
        return Enumerable.Range(0, table.Length)
            .TakeWhile(_ => current != end)
            .Select(_ =>
            {
                var node = current;
                current = _Field(table, node, NEXT_SIBLING);
                return node;
            });
    }

    private static IEnumerable<RomFsFile> _Walk(byte[] dirs, byte[] files, uint dir, string path, RomFsOverlay? overlay)
    {
        const int firstFile = 0x0C, firstChild = 0x08, nameSize = 0x14, name = 0x18;
        var entries = _Siblings(files, _Field(dirs, dir, firstFile)).Select(node => _File(files, node, path, overlay));
        var children = _Siblings(dirs, _Field(dirs, dir, firstChild)).SelectMany(child =>
        {
            var length = (int)_Field(dirs, child, nameSize);
            var childName = Encoding.Unicode.GetString(dirs, (int)child + name, length);
            return _Walk(dirs, files, child, path + PATH_SEPARATOR + childName, overlay);
        });
        return entries.Concat(children);
    }

    private static RomFsFile _File(byte[] files, uint node, string path, RomFsOverlay? overlay)
    {
        const int position = 0x08, length = 0x10, nameSize = 0x1C, nameField = 0x20;
        var entry = files.AsSpan((int)node);
        var name = Encoding.Unicode.GetString(files, (int)node + nameField, (int)_Field(files, node, nameSize));
        var fullPath = path + PATH_SEPARATOR + name;
        overlay?.Replace(fullPath, entry[position..], entry[length..]);
        var offset = (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[position..]);
        var size = (long)BinaryPrimitives.ReadUInt64LittleEndian(entry[length..]);
        return new RomFsFile(fullPath, offset, size);
    }

    public byte[] Read(RomFsFile file)
    {
        var data = new byte[file.Size];
        _stream.Position = _fileData + file.Offset;
        _stream.ReadExactly(data);
        return data;
    }

    public void CopyTo(RomFsFile file, Stream destination)
    {
        const int bufferBytes = 1048576;
        using var source = _stream.Slice(_fileData + file.Offset, file.Size);
        source.CopyTo(destination, bufferBytes);
        _stream.Position = _fileData + file.Offset + source.Position;
        if (source.Position != file.Size) throw new EndOfStreamException();
    }
}
