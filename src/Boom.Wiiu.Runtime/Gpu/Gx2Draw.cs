using static BitHelper;
namespace Boom.Wiiu.Gpu;

internal static class Gx2Draw
{
    private const int NO_BASE_VERTEX = 0, NO_INDICES = 0, NO_INDEX_TYPE = 0, FIRST_INDEX = 0;
    private const int MIP_BYTES = 0x28, MIP_DATA = 0x2C, IMAGE_BYTES = 0x20, IMAGE = 0x24;
    private const int ELEMENT_COUNT = 8, ELEMENT_SIZE = 4, DATA = 0x0C;

    public static long DrawsThisFrame;

    [Export("gx2", "GX2DrawEx")]
    public static void DrawEx(Cpu c)
    {
        uint mode = c.r3, count = c.r4, first = c.r5, instances = c.r6;
        Interlocked.Increment(ref DrawsThisFrame);
        var s = Gx2State.State;
        GpuThread.DrawOrInvalidate(() => Renderer.Draw(s, mode, count, first, instances, NO_INDEX_TYPE, NO_INDICES, NO_BASE_VERTEX));
    }

    [Export("gx2", "GX2DrawIndexedEx")]
    public static void DrawIndexedEx(Cpu c)
    {
        uint mode = c.r3, count = c.r4, type = c.r5, indices = c.r6, baseVertex = c.r7, instances = c.r8;
        Interlocked.Increment(ref DrawsThisFrame);
        var s = Gx2State.State;
        GpuThread.DrawOrInvalidate(() => Renderer.Draw(s, mode, count, FIRST_INDEX, instances, type, indices, (int)baseVertex));
    }

    [Export("gx2", "GX2ClearColor")]
    public static void ClearColor(Cpu c)
    {
        uint cb = c.r3;
        float r = (float)c.f1, g = (float)c.f2, b = (float)c.f3, a = (float)c.f4;
        GpuThread.Invoke(() => Renderer.ClearColor(cb, r, g, b, a));
    }

    [Export("gx2", "GX2ClearDepthStencilEx")]
    public static void ClearDepthStencil(Cpu c)
    {
        uint db = c.r3, stencil = c.r4, mode = c.r5;
        var depth = (float)c.f1;
        GpuThread.Invoke(() => Renderer.ClearDepthStencil(db, depth, stencil, mode));
    }

    [Export("gx2", "GX2CopySurface")]
    public static void CopySurface(Cpu c)
    {
        uint src = c.r3, srcMip = c.r4, srcSlice = c.r5, dst = c.r6, dstMip = c.r7, dstSlice = c.r8;
        GpuThread.Invoke(() => Renderer.CopySurface(src, srcMip, srcSlice, dst, dstMip, dstSlice));
    }

    [Export("gx2", "GX2ConvertDepthBufferToTextureSurface")]
    public static void ConvertDepthBuffer(Cpu c)
    {
        uint db = c.r3, dst = c.r4, mip = c.r5, slice = c.r6;
        GpuThread.Invoke(() => Renderer.ConvertDepth(db, dst, mip, slice));
    }

    [Export("gx2", "GX2CopyColorBufferToScanBuffer")]
    public static void CopyToScanBuffer(Cpu c)
    {
        uint cb = c.r3, target = c.r4;
        GpuThread.Invoke(() => Renderer.CopyToScanBuffer(cb, target));
    }

    private const uint ATTRIB_BUFFER = 0x01, TEXTURE = 0x02, UNIFORM_BLOCK = 0x04, SHADER = 0x08, CPU_MASK = 0x40;

    [Export("gx2", "GX2Invalidate")]
    public static void Invalidate(Cpu c)
    {
        uint mode = c.r3, addr = c.r4, size = c.r5;
        void Apply()
        {
            if (HasAny(mode, Combine(TEXTURE, CPU_MASK))) Surfaces.Invalidate(addr, size);
            if (HasAny(mode, Combine(ATTRIB_BUFFER, CPU_MASK))) Renderer.InvalidateBuffers(addr, size);
            if (!HasAny(mode, SHADER)) return;

            Renderer.InvalidateShaders();
        }

        if (HasAny(mode, SHADER)) { GpuThread.DrawOrInvalidate(Apply); return; }

        GpuThread.Invalidate(Apply);
    }

    [Export("gx2", "GX2RInvalidateSurface")]
    [Export("gx2", "GX2RUnlockSurfaceEx")]
    public static void InvalidateSurface(Cpu c)
    {
        uint addr = M.R32(c.r3 + IMAGE), size = M.R32(c.r3 + IMAGE_BYTES), mips = M.R32(c.r3 + MIP_DATA), mipSize = M.R32(c.r3 + MIP_BYTES);
        GpuThread.Invalidate(() =>
        {
            Surfaces.Invalidate(addr, size);
            if (mips != 0) Surfaces.Invalidate(mips, mipSize);
        });
    }

    [Export("gx2", "GX2RUnlockBufferEx")]
    [Export("gx2", "GX2RInvalidateBuffer")]
    public static void InvalidateBuffer(Cpu c)
    {
        uint addr = M.R32(c.r3 + DATA), size = M.R32(c.r3 + ELEMENT_SIZE) * M.R32(c.r3 + ELEMENT_COUNT);
        GpuThread.Invalidate(() => Renderer.InvalidateBuffers(addr, size));
    }

    [Export("gx2", "GX2Flush")]
    public static void Flush(Cpu c) => GpuThread.FlushInvalidations();
}
