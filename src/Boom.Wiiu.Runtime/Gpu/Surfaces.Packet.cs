namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Surfaces
{
    internal static bool CurrentTarget(TargetDesc target, out int scale)
    {
        scale = RenderQuality.NATIVE;
        var d = target.Surface;
        if (target.Mip != 0 || GlFormat.From(d.Format, target.IsDepth) is not { } format) return false;

        scale = format.Compressed ? RenderQuality.NATIVE : RenderQuality.CURRENT.Scale(d.Width, d.Height, d.Format, target.IsDepth, d.Dim, false);
        var key = new SurfaceKey(d.Image, d.Width, d.Height, _Layers(d), d.Format, _GlTarget(d.Dim), target.IsDepth, MIP_LEVELS, scale);
        return CACHE.TryGetValue(key, out var s) && s.GpuWritten && s.WriteBackSize == EMPTY_RANGE &&
            GPU_WRITTEN_AT.Find(d.Image, d.Width, d.Height) == s;
    }

    private static bool _CanRecordWriter(GlSurface gpu, SurfaceDesc d, uint elements, bool cachedIndices) =>
        gpu.Fmt.Compressed
            ? gpu.Address == d.Image && _View(gpu).CanRecordCompressed(_View(d), elements, gpu.GpuWritten, gpu.Dirty, cachedIndices)
            : gpu.Format == d.Format;

    internal static bool CachedTexture(uint texture, uint elements, bool cachedIndices, out GlSurface? surface)
    {
        surface = null;
        if (texture == 0) return true;

        var d = SurfaceDesc.Read(texture);
        surface = GPU_WRITTEN_AT.FindAlias(d.Image, d.Width, d.Height);
        if (surface != null) return true;

        if (GPU_WRITTEN_AT.Find(d.Image, d.Width, d.Height) is { } gpu)
        {
            if (!_CanRecordWriter(gpu, d, elements, cachedIndices)) return false;

            surface = gpu;
            return true;
        }

        if (_HasCubeMips(d, texture)) return false;

        var key = new SurfaceKey(d.Image, d.Width, d.Height, _Layers(d), d.Format, _GlTarget(d.Dim), false, MIP_LEVELS);
        return CACHE.TryGetValue(key, out surface) && !surface.Dirty && !surface.GpuWritten && surface.CheckedFrame == Frame;
    }
}
