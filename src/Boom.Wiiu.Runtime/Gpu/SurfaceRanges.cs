using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal class SurfaceMemory(uint address, uint minimumBytes)
{
    internal readonly uint Address = address;
    internal bool GpuWritten;
    internal bool Dirty = true;
    internal uint ByteSize = minimumBytes, WriteBackSize, MipAddress, MipBytes;
    internal readonly uint MinimumBytes = minimumBytes;
}

internal sealed class SurfaceRanges
{
    private readonly struct PageVisitor(List<SurfaceMemory>?[] pages, uint address, ulong end, bool all) : IPixelVisitor
    {
        public void Visit(int index)
        {
            if (pages[index] is not { } bucket) return;

            Scan(bucket);
        }

        public void Scan(List<SurfaceMemory> bucket)
        {
            var range = new Invalidation(bucket, address, end, all);
            PixelTraversal.Apply(ref range, FIRST, bucket.Count);
        }
    }

    private readonly struct Invalidation(List<SurfaceMemory> surfaces, uint address, ulong end, bool all) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var surface = surfaces[index];
            if (surface.Dirty || surface.GpuWritten && surface.WriteBackSize == EMPTY) return;

            var bytes = surface.GpuWritten ? surface.WriteBackSize : surface.ByteSize;
            var mipOverlap = surface.MipBytes != EMPTY && address < (ulong)surface.MipAddress + surface.MipBytes && end > surface.MipAddress;
            if (!all && !mipOverlap && (address >= (ulong)surface.Address + bytes || end <= surface.Address)) return;

            surface.Dirty = true;
        }
    }

    private const int PAGE_SHIFT = 20, FIRST = 0, INCLUSIVE = 1;
    private const uint EMPTY = 0;
    private readonly List<SurfaceMemory>?[] _pages = new List<SurfaceMemory>?[_Page(uint.MaxValue) + INCLUSIVE];
    private readonly List<SurfaceMemory> _mipmapped = [];
    private uint _maxSurfaceBytes;

    internal void Add(SurfaceMemory surface, bool hasMips)
    {
        if (hasMips) _mipmapped.Add(surface);
        else (_pages[_Page(surface.Address)] ??= []).Add(surface);

        _maxSurfaceBytes = Math.Max(_maxSurfaceBytes, surface.ByteSize);
    }

    internal void RecordUpload(SurfaceMemory surface, uint bytes)
    {
        surface.ByteSize = Math.Max(surface.MinimumBytes, bytes);
        _maxSurfaceBytes = Math.Max(_maxSurfaceBytes, surface.ByteSize);
    }

    internal void RecordWriteBack(SurfaceMemory surface, uint bytes)
    {
        surface.WriteBackSize = bytes;
        _maxSurfaceBytes = Math.Max(_maxSurfaceBytes, bytes);
    }

    internal void Invalidate(uint address, uint size) => _Invalidate(address, (ulong)address + size, false);

    internal void InvalidateAll() => _Invalidate(FIRST, uint.MaxValue, true);

    private static int _Page(uint address) => (int)ShiftRight(address, PAGE_SHIFT);

    private void _Invalidate(uint address, ulong end, bool all)
    {
        var first = _Page(address - Math.Min(address, _maxSurfaceBytes));
        var last = _Page((uint)Math.Min(end, uint.MaxValue));
        var pages = new PageVisitor(_pages, address, end, all);
        pages.Scan(_mipmapped);
        PixelTraversal.Apply(ref pages, first, last - first + INCLUSIVE);
    }
}
