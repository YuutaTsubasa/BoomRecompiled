using ZstdSharp;

namespace Boom.Formats.Wiiu;

public sealed class WuaArchive : IDisposable
{
    internal const int BLOCK_BYTES = 65536;
    private const int CACHE_SLOTS = 64, MISSING = -1;
    private const string CORRUPT_BLOCK = "Invalid WUA compressed block.";
    private readonly FileStream _stream;
    private readonly long[] _offsets;
    private readonly byte[] _compressed = new byte[BLOCK_BYTES];
    private readonly (int Index, byte[]? Data)[] _cache = new (int, byte[]?)[CACHE_SLOTS];
    private Decompressor? _decoder;
    private bool _disposed;

    public IReadOnlyList<FstFile> Files { get; }

    public WuaArchive(string path)
    {
        _stream = File.OpenRead(path);
        try
        {
            (_offsets, Files) = WuaIndex.Load(_stream);
        }
        catch
        {
            _stream.Dispose();
            throw;
        }
    }

    public int ReadAt(FstFile file, long position, Span<byte> destination)
    {
        const int eof = 0;
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        lock (_stream)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var capacity = WuaIndex.Capacity(_offsets);
            if (file.Offset < 0 || file.Size < 0 || file.Offset > capacity - file.Size)
                throw new ArgumentOutOfRangeException(nameof(file));

            if (position >= file.Size || destination.IsEmpty) return eof;

            var length = (int)Math.Min(destination.Length, file.Size - position);
            _Copy(file.Offset + position, destination[..length]);
            return length;
        }
    }

    private void _Copy(long offset, Span<byte> destination)
    {
        var split = BlockRange.Split(offset, destination.Length, BLOCK_BYTES);
        if (split > 0)
        {
            _Copy(offset, destination[..split]);
            _Copy(offset + split, destination[split..]);
            return;
        }

        var data = _ReadBlock(checked((int)(offset / BLOCK_BYTES)));
        data.AsSpan((int)(offset % BLOCK_BYTES), destination.Length).CopyTo(destination);
    }

    private byte[] _ReadBlock(int index)
    {
        ref var slot = ref _cache[index % CACHE_SLOTS];
        if (slot.Index == index && slot.Data != null) return slot.Data;

        var start = _offsets[index];
        var length = (int)(_offsets[index + 1] - start);
        var data = slot.Data ?? new byte[BLOCK_BYTES];
        slot.Index = MISSING;
        _stream.Position = start;
        if (length == BLOCK_BYTES) _stream.ReadExactly(data);
        else _Decompress(length, data);

        slot = (index, data);
        return data;
    }

    private void _Decompress(int length, byte[] data)
    {
        var packed = _compressed.AsSpan()[..length];
        _stream.ReadExactly(packed);
        _decoder ??= new Decompressor();
        try
        {
            if (!_decoder.TryUnwrap(packed, data, out var written) || written != BLOCK_BYTES)
                throw new InvalidDataException(CORRUPT_BLOCK);
        }
        catch (ZstdException error) { throw new InvalidDataException(CORRUPT_BLOCK, error); }
    }

    public void Dispose()
    {
        lock (_stream)
        {
            if (_disposed) return;

            _disposed = true;
            _stream.Dispose();
            _decoder?.Dispose();
            Array.Clear(_cache);
        }
    }
}
