namespace Boom.Wiiu.Gpu;

internal sealed class ShortIndexCache(ShortIndexCache.Upload upload)
{
    internal delegate void Upload(int byteOffset, ReadOnlySpan<ushort> data);
    internal readonly record struct Slice(int ByteOffset, uint Min, uint Max);
    private readonly record struct Key(uint Address, int Count, ushort Restart, bool Swap);

    internal const int CAPACITY_BYTES = 8 * 1024 * 1024;
    private const int INDEX_BYTES = sizeof(ushort), SMALL_DRAW_LIMIT = 2048, CAPACITY = CAPACITY_BYTES / INDEX_BYTES, START = 0;
    private readonly Dictionary<Key, Slice> _slices = [];
    private readonly ushort[] _snapshot = new ushort[CAPACITY];
    private int _next;

    internal static bool Supports(uint count) =>
        count is > SMALL_DRAW_LIMIT and <= CAPACITY && IndexExpansion.CanPack((int)count);

    internal bool TryFind(uint address, ReadOnlySpan<ushort> source, ushort restart, bool swap, out Slice slice)
    {
        if (_slices.TryGetValue(new(address, source.Length, restart, swap), out var found) &&
            source.SequenceEqual(_snapshot.AsSpan(found.ByteOffset / INDEX_BYTES, source.Length)))
        {
            slice = found;
            return true;
        }

        slice = default;
        return false;
    }

    internal Slice Get(uint address, ReadOnlySpan<ushort> source, ushort restart, bool swap, Span<ushort> staging)
    {
        if (!Supports((uint)source.Length)) throw new ArgumentOutOfRangeException(nameof(source));

        if (staging.Length < source.Length) throw new ArgumentException(nameof(staging));

        if (TryFind(address, source, restart, swap, out var slice)) return slice;

        if (source.Length > CAPACITY - _next)
        {
            _slices.Clear();
            _next = START;
        }

        var snapshot = _snapshot.AsSpan(_next, source.Length);
        source.CopyTo(snapshot);
        var packed = staging[..source.Length];
        var (min, max) = IndexExpansion.Pack(snapshot, packed, restart, swap);
        var offset = _next * INDEX_BYTES;
        upload(offset, packed);
        _next += source.Length;
        return _slices[new(address, source.Length, restart, swap)] = new(offset, min, max);
    }
}
