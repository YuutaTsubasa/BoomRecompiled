using Boom.Wiiu;
using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private const int PAGE_HEIGHT = 72, PAGE_BASE = 46, ROUND = 10, GLOSS = 36, LIP = 7, OUTLINE = 3, PIXEL = 1;
    private const uint ALPHA = 0xff000000, WHITE = 0xffffff;
    private const uint RAIL = 0x115885, CAP = 0x0274a0, SHINE = 0x409ccb, SHADE = 0x01427c, LIGHT = 0x058fca;
    private const uint LIT_RIM = 0x13fcff, LIT_CAP = 0x91ffff, LIT_SHINE = 0x00a6cd, LIT_SHADE = 0x008bbd;
    private const int W = BUTTON_W, H = BUTTON_H;
    private static uint _texture;
    private static volatile bool _visible;
    private static bool _dirty;
    private const int BUTTON_W = 408, BUTTON_H = PAGE_HEIGHT, BUTTON_Y = 560;
    private const int BUTTON_X = (ScreenLayout.CANVAS_WIDTH - BUTTON_W) / HALVES;
    private const int EDGE = 2, LABEL = 28, MID = PAGE_BASE, ICON = 34, NAME = 222;
    private const int ARROW = 10, ARROW_Y = 31, STROKE = 4;
    private const uint FACE = 0x030912;
    private const string ACCEPT = "A";
    private static bool _focused;

    private static SDL_Rect _Button(SDL_Rect tv) => new()
    {
        x = tv.x + BUTTON_X * tv.w / ScreenLayout.CANVAS_WIDTH,
        y = tv.y + BUTTON_Y * tv.h / ScreenLayout.CANVAS_HEIGHT,
        w = BUTTON_W * tv.w / ScreenLayout.CANVAS_WIDTH,
        h = BUTTON_H * tv.h / ScreenLayout.CANVAS_HEIGHT
    };

    internal static bool HitButton(float mx, float my, int ww, int wh, SDL_Rect tv)
    {
        if (!_visible) return false;

        var (x, y, scale) = ScreenLayout.Fit(ww, wh);
        var r = _Button(tv);
        return mx >= x + scale * r.x && mx < x + scale * (r.x + r.w)
            && my >= y + scale * r.y && my < y + scale * (r.y + r.h);
    }

    internal static void PauseEntry(bool visible, bool focused)
    {
        if (!visible) { Hide(); return; }

        if (_visible && _focused == focused) return;

        lock (GATE)
        {
            if (_surface == null) _Init();
            _focused = focused;
            _Box(ORIGIN, ORIGIN, BUTTON_W, BUTTON_H, FACE);
            _PageButton(ORIGIN, focused, ORIGIN, BUTTON_W);
            if (focused) _Text(ACCEPT, ICON, MID, LABEL, WHITE, BOLD, true);
            else IndexRange.Apply(ARROW, i =>
            {
                _Box(ICON - ARROW + i, ARROW_Y + i, STROKE, EDGE, WHITE);
                _Box(ICON + ARROW - i, ARROW_Y + i, STROKE, EDGE, WHITE);
            });
            _Text(TITLE, NAME, MID + EDGE, LABEL, SHADE, BOLD, true);
            _Text(TITLE, NAME, MID, LABEL, WHITE, BOLD, true);
            SDL_RenderPresent(_renderer);
            _dirty = true;
            _visible = true;
        }
    }

    internal static void Hide() => _visible = false;

    private static uint _Texture()
    {
        if (_texture == ORIGIN)
        {
            uint texture;
            Gl.CreateTextures(Gl.TEXTURE_2D, TEXTURE_COUNT, &texture);
            Gl.TextureStorage2D(texture, LEVELS, Gl.RGBA8, W, H);
            _texture = texture;
        }

        if (_dirty) Gl.TextureSubImage2D(_texture, ORIGIN, ORIGIN, ORIGIN, W, H, Gl.BGRA, Gl.UNSIGNED_BYTE, (void*)_surface->pixels);
        _dirty = false;
        return _texture;
    }

    internal static (uint Texture, SDL_Rect Target, int Width, int Height) Artwork(SDL_Rect tv)
    {
        if (tv.w <= ORIGIN || !_visible) return default;

        lock (GATE) return (_Texture(), _Button(tv), BUTTON_W, BUTTON_H);
    }

    private static uint _MixPage(uint a, uint b, int i, int length)
    {
        uint Blend(int start, int end) => (uint)(start + (end - start) * i / length);
        return ALPHA + BitHelper.ShiftLeft(Blend(_Red(a), _Red(b)), RED) + BitHelper.ShiftLeft(Blend(_Green(a), _Green(b)), GREEN)
            + Blend((byte)a, (byte)b);
    }

    private static void _PageButton(int y, bool selected, int left, int right)
    {
        var rim = selected ? LIT_RIM : RAIL;
        var cap = selected ? LIT_CAP : SHINE;
        var body = selected ? LIT_SHADE : SHADE;
        var gloss = selected ? LIT_SHINE : CAP;
        var light = selected ? LIT_RIM : LIGHT;
        var border = selected ? WHITE : CAP;
        IndexRange.Apply(PAGE_HEIGHT, line =>
        {
            var distance = line - GLOSS;
            var x = left + ROUND * distance * distance / (GLOSS * GLOSS);
            var width = right - x - (x - left);
            var depth = Math.Min(line, PAGE_HEIGHT - PIXEL - line);
            _Box(x, y + line, width, PIXEL, rim);
            if (depth < OUTLINE) return;

            _Box(x + OUTLINE, y + line, width - HALVES * OUTLINE, PIXEL, border);
            if (depth < LIP) return;

            var tint = line < GLOSS ? _MixPage(cap, gloss, line, GLOSS)
                : _MixPage(body, light, distance, GLOSS);
            _Box(x + LIP, y + line, width - HALVES * LIP, PIXEL, tint);
        });
    }
}
