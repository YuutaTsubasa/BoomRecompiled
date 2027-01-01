using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SurfaceRangeTests
{
    private const uint IMAGE = 0x101F_FF00, MIP = 0x7040_0000, SIZE = 512, BYTE = 1;
    private const uint GROWN = 0x0100_0000, WRAPPING = uint.MaxValue - SIZE, EMPTY = 0;

    internal static void Boundaries()
    {
        var ranges = new SurfaceRanges();
        var surface = new SurfaceMemory(IMAGE, SIZE) { Dirty = false };
        ranges.Add(surface, hasMips: false);
        ranges.Invalidate(IMAGE - SIZE, SIZE);
        ranges.Invalidate(IMAGE + SIZE, BYTE);
        Equal(false, surface.Dirty);
        ranges.Invalidate(IMAGE + SIZE - BYTE, BYTE);
        Equal(true, surface.Dirty);
        surface.Dirty = false;
        ranges.RecordUpload(surface, GROWN);
        ranges.Invalidate(IMAGE + GROWN - BYTE, BYTE);
        Equal(true, surface.Dirty);
        surface.Dirty = false;
        ranges.RecordUpload(surface, BYTE);
        ranges.Invalidate(IMAGE + GROWN - BYTE, BYTE);
        Equal(false, surface.Dirty);
        ranges.Invalidate(IMAGE + SIZE - BYTE, BYTE);
        Equal(true, surface.Dirty);
    }

    internal static void WriteBack()
    {
        var ranges = new SurfaceRanges();
        var gpu = new SurfaceMemory(IMAGE, SIZE) { Dirty = false, GpuWritten = true };
        var cpu = new SurfaceMemory(IMAGE, SIZE) { Dirty = false };
        ranges.Add(gpu, hasMips: false);
        ranges.Add(cpu, hasMips: false);
        ranges.InvalidateAll();
        Equal(false, gpu.Dirty);
        Equal(true, cpu.Dirty);
        ranges.RecordWriteBack(gpu, BYTE);
        ranges.Invalidate(IMAGE + BYTE, SIZE);
        Equal(false, gpu.Dirty);
        ranges.RecordWriteBack(gpu, GROWN);
        ranges.Invalidate(IMAGE + GROWN - BYTE, BYTE);
        Equal(true, gpu.Dirty);
    }

    internal static void Mipmaps()
    {
        var ranges = new SurfaceRanges();
        var cube = new SurfaceMemory(IMAGE, SIZE) { Dirty = false, MipAddress = MIP, MipBytes = SIZE };
        var high = new SurfaceMemory(WRAPPING, SIZE) { Dirty = false };
        ranges.Add(cube, hasMips: true);
        ranges.Add(high, hasMips: false);
        ranges.Invalidate(MIP + SIZE, SIZE);
        Equal(false, cube.Dirty);
        ranges.Invalidate(MIP, BYTE);
        Equal(true, cube.Dirty);
        cube.Dirty = false;
        cube.MipAddress = uint.MaxValue;
        ranges.Invalidate(MIP, SIZE);
        ranges.Invalidate(EMPTY, SIZE);
        Equal(false, cube.Dirty);
        Equal(false, high.Dirty);
        ranges.Invalidate(WRAPPING + BYTE, SIZE);
        Equal(true, cube.Dirty);
        Equal(true, high.Dirty);
        high.Dirty = false;
        cube.Dirty = false;
        ranges.Invalidate(IMAGE + BYTE, EMPTY);
        Equal(true, cube.Dirty);
        Equal(false, high.Dirty);
        ranges.InvalidateAll();
        Equal(true, high.Dirty);
    }
}
