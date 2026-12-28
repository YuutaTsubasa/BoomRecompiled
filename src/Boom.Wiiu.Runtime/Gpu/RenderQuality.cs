namespace Boom.Wiiu.Gpu;

internal readonly record struct RenderQuality(int Television, int Shadows)
{
    private const int TV_WIDTH = 1280, TV_HEIGHT = 720, SHADOW_EDGE = 256, TEXTURE_2D = 1;
    private const uint SHADOW_MAP = 0x80E, DEPTH_STENCIL = 0x11;
    internal const int NATIVE = 1;
    internal static readonly RenderQuality CURRENT = new(VideoOptions.TvScale, VideoOptions.ShadowScale);

    internal int Scale(uint width, uint height, uint format, bool depth, uint dim, bool copy = false)
    {
        if (dim != TEXTURE_2D) return NATIVE;

        if (width == TV_WIDTH && height == TV_HEIGHT) return Television;

        return !copy && width == SHADOW_EDGE && height == SHADOW_EDGE && format == (depth ? DEPTH_STENCIL : SHADOW_MAP)
            ? Shadows : NATIVE;
    }
}
