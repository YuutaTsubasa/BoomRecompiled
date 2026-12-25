using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal static unsafe class NativePause
{
    private const string SETTER = "GPAUSE_PAUSESCREEN_SET__15BRB_HUDDualViewFb";
    private const int WORD_BYTES = sizeof(uint), STORE_OFFSET = WORD_BYTES, OPCODE_SHIFT = 16;
    private const uint LOAD_HIGH = 0x3D80, STORE_BYTE = 0x988C, NO_ADDRESS = 0;
    private const int OPTIONS_X = 960, EXIT_X = 1120, ICON_Y = 98, STRIP_WIDTH = EXIT_X - OPTIONS_X + 1;
    private const int ORIGIN = 0, LEVEL = 0, LEVEL_COUNT = 1, ROWS = 1, OBJECT_COUNT = 1, FRAME_GAP = 3;
    private const int MIN_RED = 108, MIN_GREEN = 150, MIN_BLUE = 188, RED_SHIFT = 16, GREEN_SHIFT = 8, CHANNEL = 255;
    private static uint _flag, _read, _draw, _strip;
    private static int _skip;
    internal static volatile bool Visible;

    internal static void Register(string symbol, uint address)
    {
        if (symbol != SETTER || address < Runtime.Image.CodeStart || address > Runtime.Image.CodeEnd - STORE_OFFSET - WORD_BYTES)
            return;

        var high = M.R32(address);
        var low = M.R32(address + STORE_OFFSET);
        if (ShiftRight(high, OPCODE_SHIFT) != LOAD_HIGH || ShiftRight(low, OPCODE_SHIFT) != STORE_BYTE) return;

        var flag = ShiftLeft(high, OPCODE_SHIFT) + (uint)(short)low;
        if (flag < Runtime.Image.DataStart || flag >= Runtime.Image.DataEnd) return;

        _flag = flag;
    }

    internal static void Observe(uint tvTexture)
    {
        if (_flag == NO_ADDRESS || M.R8(_flag) == 0 || tvTexture == 0)
        {
            Visible = false;
            _skip = ORIGIN;
            return;
        }

        if (_skip > 0) { _skip--; return; }

        _skip = FRAME_GAP;
        if (_strip == 0) _PrepareStrip();
        Gl.NamedFramebufferTexture(_read, Gl.COLOR_ATTACHMENT0, tvTexture, LEVEL);
        Gl.Disable(Gl.SCISSOR_TEST);
        Gl.BlitNamedFramebuffer(_read, _draw, OPTIONS_X, ICON_Y, OPTIONS_X + STRIP_WIDTH, ICON_Y + ROWS,
            ORIGIN, ORIGIN, STRIP_WIDTH, ROWS, Gl.COLOR_BUFFER_BIT, Gl.NEAREST);
        Gl.Enable(Gl.SCISSOR_TEST);
        var pixels = stackalloc uint[STRIP_WIDTH];
        Gl.GetTextureImage(_strip, LEVEL, Gl.BGRA, Gl.UNSIGNED_BYTE, STRIP_WIDTH * WORD_BYTES, pixels);
        Visible = IsRoot(pixels[ORIGIN], pixels[EXIT_X - OPTIONS_X]);
    }

    internal static bool IsRoot(uint options, uint exit) => _Lit(options) && _Lit(exit);

    private static bool _Lit(uint pixel) =>
        Extract(pixel, RED_SHIFT, CHANNEL) >= MIN_RED && Extract(pixel, GREEN_SHIFT, CHANNEL) >= MIN_GREEN &&
        Mask(pixel, CHANNEL) >= MIN_BLUE;

    private static void _PrepareStrip()
    {
        uint texture, read, draw;
        Gl.CreateTextures(Gl.TEXTURE_2D, OBJECT_COUNT, &texture);
        Gl.TextureStorage2D(texture, LEVEL_COUNT, Gl.RGBA8, STRIP_WIDTH, ROWS);
        Gl.CreateFramebuffers(OBJECT_COUNT, &read);
        Gl.CreateFramebuffers(OBJECT_COUNT, &draw);
        Gl.NamedFramebufferTexture(draw, Gl.COLOR_ATTACHMENT0, texture, LEVEL);
        _read = read;
        _draw = draw;
        _strip = texture;
    }
}
