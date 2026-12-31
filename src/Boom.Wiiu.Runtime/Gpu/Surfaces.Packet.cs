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

    internal static bool CachedTexture(uint texture, out GlSurface? surface, out bool sampled)
    {
        sampled = false;
        surface = null;
        if (texture == 0) return true;

        var d = SurfaceDesc.Read(texture);
        if (ALIAS_BY_ADDRESS.TryGetValue((d.Image, d.Width, d.Height), out surface)) return true;

        if (GPU_WRITTEN_AT.Find(d.Image, d.Width, d.Height) is { } gpu)
        {
            if (!_CanSample(gpu, d)) return false;

            surface = gpu;
            return true;
        }

        var levels = MIP_LEVELS;
        if (_HasCubeMips(d, texture))
        {
            Span<SurfaceDesc> mips = stackalloc SurfaceDesc[(int)d.Mips];
            levels = _CubeLevels(d, GlFormat.From(d.Format, false)!.Value, texture, mips, MIP_LEVELS, BASE_MIP);
        }

        var key = new SurfaceKey(d.Image, d.Width, d.Height, _Layers(d), d.Format, _GlTarget(d.Dim), false, levels);
        if (!CACHE.TryGetValue(key, out surface) || surface.Dirty || surface.GpuWritten) return false;

        if (surface.CheckedFrame == Frame) return true;

        sampled = levels == MIP_LEVELS && M.IsMapped(d.Image, Math.Max(MIN_BYTES, d.ImageSize)) && _SampleHash(d) == surface.ContentHash;
        return sampled;
    }

    private static bool _CanSample(GlSurface gpu, SurfaceDesc d) => gpu.Fmt.Compressed
        ? !gpu.Dirty && _CanReuse(gpu, d, false)
        : _MatchesFormat(gpu, d, GlFormat.From(d.Format, false));
}
