using System.Buffers.Binary;

namespace Boom.Formats.Ctr;

internal sealed class RomFsOverlay(SubStream source, long tableStart, byte[] table, long dataStart,
    IReadOnlyDictionary<string, string> replacements) : Stream
{
    private readonly record struct Asset(string Path, long Size);
    private const int ALIGNMENT = 16, START = 0;
    private const string PREFIX = "romfs";
    private readonly List<long> _starts = [];
    private readonly List<Asset> _assets = [];
    private long _length = source.Length;

    internal void Replace(string path, Span<byte> offset, Span<byte> size)
    {
        if (!replacements.TryGetValue(PREFIX + path, out var file)) return;

        var bytes = new FileInfo(file).Length;
        var start = _Align(_length);
        BinaryPrimitives.WriteInt64LittleEndian(offset, checked(start - dataStart));
        BinaryPrimitives.WriteInt64LittleEndian(size, bytes);
        _length = _Align(checked(start + bytes));
        if (bytes == START) return;

        _starts.Add(start);
        _assets.Add(new Asset(file, bytes));
    }

    private static long _Align(long position) => checked((position + ALIGNMENT - 1) / ALIGNMENT * ALIGNMENT);

    public override long Length => _length;
    public override long Position { get; set; }
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => Position + offset,
        _ => Length + offset
    };

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (Position >= Length || buffer.IsEmpty) return START;

        var read = Position < source.Length ? _ReadSource(buffer) : _ReadAsset(buffer);
        Position += read;
        return read;
    }

    private int _ReadSource(Span<byte> buffer)
    {
        source.Position = Position;
        var read = source.Read(buffer);
        var left = Math.Max(tableStart, Position);
        var right = Math.Min(tableStart + table.Length, Position + read);
        if (left < right)
            table.AsSpan((int)(left - tableStart), (int)(right - left)).CopyTo(buffer[(int)(left - Position)..]);

        return read;
    }

    private int _ReadAsset(Span<byte> buffer)
    {
        var index = _starts.BinarySearch(Position);
        if (index < START)
        {
            var insertionPoint = -(index + 1);
            index = insertionPoint - 1;
        }

        if (index < START) return _ReadPadding(buffer, _Align(source.Length));

        var asset = _assets[index];
        var offset = Position - _starts[index];
        if (offset >= asset.Size) return _ReadPadding(buffer, _Align(_starts[index] + asset.Size));

        using var file = File.OpenRead(asset.Path);
        file.Position = offset;
        var count = (int)Math.Min(buffer.Length, asset.Size - offset);
        file.ReadExactly(buffer[..count]);
        return count;
    }

    private int _ReadPadding(Span<byte> buffer, long end)
    {
        var count = (int)Math.Min(end - Position, buffer.Length);
        buffer[..count].Clear();
        return count;
    }
}
