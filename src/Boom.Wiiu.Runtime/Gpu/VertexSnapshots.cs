namespace Boom.Wiiu.Gpu;

internal sealed class VertexSnapshots
{
    internal sealed class Slice(ReadOnlyMemory<byte> bytes)
    {
        private long _generation;
        private uint _buffer;
        private nint _offset;
        internal ReadOnlySpan<byte> Bytes => bytes.Span;

        internal bool TryGetUpload(long generation, out uint buffer, out nint offset)
        {
            buffer = _buffer;
            offset = _offset;
            return buffer != 0 && _generation == generation;
        }

        internal void Uploaded(long generation, uint buffer, nint offset) =>
            (_generation, _buffer, _offset) = (generation, buffer, offset);
    }

    internal const int MIN_BYTES = 32 * 1024;
    internal const int CAPACITY = 16 * 1024 * 1024;
    private const int START = 0;

    private readonly Dictionary<(uint Address, int Length), Slice> _latest = [];
    private readonly byte[] _storage = GC.AllocateUninitializedArray<byte>(CAPACITY);
    private int _used;
    private bool _full;

    internal void RecycleAfterDrain()
    {
        if (!_full) return;

        _latest.Clear();
        _used = START;
        _full = false;
    }

    internal Slice? Capture(uint address, ReadOnlySpan<byte> source)
    {
        if (source.Length < MIN_BYTES) return null;

        var key = (address, source.Length);
        if (_latest.TryGetValue(key, out var prior) && source.SequenceEqual(prior.Bytes)) return prior;

        if (source.Length > CAPACITY - _used)
        {
            _full = true;
            return null;
        }

        var destination = _storage.AsMemory(_used, source.Length);
        source.CopyTo(destination.Span);
        _used += source.Length;
        return _latest[key] = new(destination);
    }
}
