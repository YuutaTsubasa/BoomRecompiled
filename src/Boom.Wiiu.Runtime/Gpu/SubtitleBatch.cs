namespace Boom.Wiiu.Gpu;

// Rise of Lyric draws a nine-slice backdrop, then separate vector glyphs
// with the backdrop texture still bound. The glyph origins can span all
// three HUD columns. Keep the entire run on the backdrop's center anchor.
internal struct SubtitleBatch
{
    private const uint PANEL_STRIDE = 20, PANEL_COUNT = 52, GLYPH_STRIDE = 8;
    private const uint BACKDROP_WIDTH = 128, BACKDROP_HEIGHT = 64, BC3 = 0x33;
    private uint _backdrop;

    internal static bool Panel(uint stride, uint count) => stride == PANEL_STRIDE && count == PANEL_COUNT;

    internal bool Begin(uint texture, uint width, uint height, uint format)
    {
        _backdrop = width == BACKDROP_WIDTH && height == BACKDROP_HEIGHT && format == BC3 ? texture : 0;
        return _backdrop != 0;
    }

    internal bool Continue(uint texture, uint stride)
    {
        if (_backdrop != 0 && texture == _backdrop && stride == GLYPH_STRIDE) return true;

        _backdrop = 0;
        return false;
    }
}
