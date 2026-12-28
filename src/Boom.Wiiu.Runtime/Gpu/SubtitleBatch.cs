namespace Boom.Wiiu.Gpu;

internal struct SubtitleBatch
{
    private const uint PANEL_STRIDE = 20, PANEL_COUNT = 52, GLYPH_STRIDE = 8;
    private const uint BACKDROP_WIDTH = 128, BACKDROP_HEIGHT = 64, BC3 = 0x33;
    private const uint NO_TEXTURE = 0;
    private uint _backdrop;

    internal static bool Panel(uint stride, uint count) => stride == PANEL_STRIDE && count == PANEL_COUNT;

    internal bool Begin(uint texture, uint width, uint height, uint format)
    {
        _backdrop = width == BACKDROP_WIDTH && height == BACKDROP_HEIGHT && format == BC3 ? texture : NO_TEXTURE;
        return _backdrop != NO_TEXTURE;
    }

    internal bool Continue(uint texture, uint stride)
    {
        if (_backdrop != NO_TEXTURE && texture == _backdrop && stride == GLYPH_STRIDE) return true;

        _backdrop = NO_TEXTURE;
        return false;
    }
}
