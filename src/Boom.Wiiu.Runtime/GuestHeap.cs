using static BitHelper;
using System.Numerics;

namespace Boom.Wiiu;

internal sealed class GuestHeap
{
    private const string ALLOC_LOG = "heap 0x{0:X8} alloc 0x{1:X8}+0x{2:X}";
    private const string FREE_LOG = "heap 0x{0:X8} free 0x{1:X8}+0x{2:X}";

    private const int BIN_COUNT = 33, NO_BLOCK = 0, DEFAULT_MASK = 63, MINIMUM_SIZE = 1;
    private const int WORD_PADDING = 3, WORD_BYTES = 4, PROBE_LIMIT = 32, DEFAULT_ALIGNMENT = 64;
    private const uint ORIGIN = 0u, WORD_MASK = 3u;

    private readonly Dictionary<uint, uint> _sizeAt = new();
    private readonly Dictionary<uint, uint> _startOf = new();
    private readonly HashSet<uint>[] _bins = Enumerable.Range(0, BIN_COUNT).Select(_ => new HashSet<uint>()).ToArray();

    private readonly int[] _alignedCount = new int[BIN_COUNT];
    private readonly Dictionary<uint, (uint Block, uint BlockSize, uint Size)> _used = new();
    private long _totalFree;
    public uint Start { get; }
    public uint End { get; }

    public GuestHeap(uint start, uint end)
    {
        Start = start;
        End = end;
        _AddFree(start, end - start);
    }

    private static int _Bin(uint size) => BitOperations.Log2(size);
    private static bool _HasAlignedAddress(uint start, uint size) => Mask(ORIGIN - start, DEFAULT_MASK) < size;

    private void _AddFree(uint start, uint size)
    {
        _sizeAt[start] = size;
        _startOf[start + size] = start;
        _bins[_Bin(size)].Add(start);
        if (_HasAlignedAddress(start, size)) _alignedCount[_Bin(size)]++;
        _totalFree += size;
    }

    private void _RemoveFree(uint start, uint size)
    {
        _sizeAt.Remove(start);
        _startOf.Remove(start + size);
        _bins[_Bin(size)].Remove(start);
        if (_HasAlignedAddress(start, size)) _alignedCount[_Bin(size)]--;
        _totalFree -= size;
    }

    private static uint? _Place(uint start, uint length, uint size, uint a, bool fromTail)
    {
        if (fromTail)
        {
            var end = (ulong)start + length;
            if (end < size) return null;

            var u = (uint)Without(end - size, (ulong)(a - 1));
            return u >= start ? u : null;
        }

        var user = (uint)Without((ulong)start + a - 1, (ulong)(a - 1));
        return (ulong)user + size <= (ulong)start + length ? user : null;
    }

    private (uint Block, uint User)? _Find(uint size, uint alignment, bool tail)
    {
        var own = _Bin(size);
        if (tail) return _FindTail(size, alignment, own);

        var fit = _FindInBin(own, size, alignment, PROBE_LIMIT);
        return fit ?? _FindLarger(own + 1, size, alignment) ?? _FindInBin(own, size, alignment, int.MaxValue);
    }

    private (uint Block, uint User)? _FindLarger(int bin, uint size, uint alignment)
    {
        if (bin >= BIN_COUNT) return null;

        if (alignment == DEFAULT_ALIGNMENT && _alignedCount[bin] == 0)
            return _FindLarger(bin + 1, size, alignment);

        return _FindInBin(bin, size, alignment, int.MaxValue) ?? _FindLarger(bin + 1, size, alignment);
    }

    private (uint Block, uint User)? _FindInBin(int bin, uint size, uint alignment, int limit)
    {
        var iterator = _bins[bin].GetEnumerator();
        return _Probe(ref iterator, Math.Min(_bins[bin].Count, limit), size, alignment);
    }

    private (uint Block, uint User)? _Probe(ref HashSet<uint>.Enumerator iterator, int count, uint size, uint alignment)
    {
        const int halves = 2;
        if (count <= 0 || !iterator.MoveNext()) return null;

        var start = iterator.Current;
        if (_Place(start, _sizeAt[start], size, alignment, false) is { } user) return (start, user);

        var middle = count / halves;
        return _Probe(ref iterator, middle, size, alignment)
            ?? _Probe(ref iterator, count - middle - 1, size, alignment);
    }

    private (uint Block, uint User)? _FindTail(uint size, uint alignment, int first)
    {
        return _bins.Skip(first).SelectMany(bin => bin)
            .Where(start => _Place(start, _sizeAt[start], size, alignment, true).HasValue)
            .Select(start => ((uint Block, uint User)?)(start, _Place(start, _sizeAt[start], size, alignment, true)!.Value))
            .MaxBy(fit => fit!.Value.Block);
    }

    public uint Alloc(uint size, int align)
    {
        if (size == 0) size = MINIMUM_SIZE;
        size = Without(size + WORD_PADDING, WORD_MASK);
        var fromTail = align < 0;
        var a = (uint)Math.Max(WORD_BYTES, Math.Abs(align));
        lock (_sizeAt)
        {
            var fit = _Find(size, a, fromTail);
            if (fit is null) return NO_BLOCK;

            var (block, user) = fit.Value;
            var length = _sizeAt[block];

            _RemoveFree(block, length);
            if (user > block) _AddFree(block, user - block);
            var tail = block + length - (user + size);
            if (tail > 0) _AddFree(user + size, tail);
            _used[user] = (user, size, size);
            if (M.CHECKED && M.Watch >= user && M.Watch < user + size) M.Note(string.Format(ALLOC_LOG, Start, user, size));
            return user;
        }
    }

    public bool Free(uint ptr)
    {
        lock (_sizeAt)
        {
            if (!_used.Remove(ptr, out var b)) return false;

            if (M.CHECKED && M.Watch >= b.Block && M.Watch < b.Block + b.BlockSize) M.Note(string.Format(FREE_LOG, Start, ptr, b.BlockSize));
            var start = b.Block;
            var size = b.BlockSize;
            if (_sizeAt.TryGetValue(start + size, out var nextSize))
            {
                _RemoveFree(start + size, nextSize);
                size += nextSize;
            }

            if (_startOf.TryGetValue(start, out var prev))
            {
                var prevSize = start - prev;
                _RemoveFree(prev, prevSize);
                start = prev;
                size += prevSize;
            }

            _AddFree(start, size);
            return true;
        }
    }

    public uint SizeOf(uint ptr)
    {
        lock (_sizeAt) return _used.TryGetValue(ptr, out var b) ? b.Size : NO_BLOCK;
    }

    public uint LargestFree(int align)
    {
        lock (_sizeAt)
        {
            var a = (uint)Math.Max(WORD_BYTES, Math.Abs(align));
            return _bins.Reverse().Select(bin => bin.Select(start =>
            {
                var length = _sizeAt[start];
                var user = (uint)Without((ulong)start + a - 1, (ulong)(a - 1));
                return user < start + length ? start + length - user : NO_BLOCK;
            }).DefaultIfEmpty().Max()).FirstOrDefault(best => best != 0);
        }
    }

    public uint TotalFree()
    {
        lock (_sizeAt) return (uint)_totalFree;
    }
}
