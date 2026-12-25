using Boom.Wiiu;
using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private enum Art { Hidden, Settings, Button }
    private const int W = ScreenLayout.CANVAS_WIDTH, H = ScreenLayout.CANVAS_HEIGHT;
    private static uint _texture;
    private static volatile Art _visible;
    private static bool _dirty;
    private const int CENTER = W / HALVES;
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
        if (_visible != Art.Button) return false;

        var (x, y, scale) = ScreenLayout.Fit(ww, wh);
        var r = _Button(tv);
        return mx >= x + scale * r.x && mx < x + scale * (r.x + r.w)
            && my >= y + scale * r.y && my < y + scale * (r.y + r.h);
    }

    internal static void PauseEntry(bool visible, bool focused)
    {
        if (!visible) { Hide(); return; }

        if (_visible == Art.Button && _focused == focused) return;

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
            _visible = Art.Button;
        }
    }

    internal static void Hide() => _visible = Art.Hidden;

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

    private static readonly uint[] BACKGROUND = new uint[W * H];
    private static bool _nativeBackground;

    internal static void Update(GameMenu menu)
    {
        var capture = _visible != Art.Settings && (GameOverlay.NativePause || !_nativeBackground);
        if (capture) GpuThread.Invoke(() => Renderer.ReadSettingsBackground(BACKGROUND));
        lock (GATE)
        {
            if (_surface == null) _Init();
            var pixels = new Span<uint>((uint*)_surface->pixels, W * H);
            if (capture)
            {
                _nativeBackground = GameOverlay.NativePause;
                _Backdrop(BACKGROUND, _nativeBackground);
                pixels.CopyTo(BACKGROUND);
            }
            else BACKGROUND.AsSpan().CopyTo(pixels);
            _Page(menu, _nativeBackground);
            SDL_RenderPresent(_renderer);
            _dirty = true;
            _visible = Art.Settings;
        }
    }

    internal static (uint Texture, SDL_Rect Target, int Width, int Height) Artwork(SDL_Rect tv)
    {
        if (tv.w <= ORIGIN || _visible == Art.Hidden) return default;

        lock (GATE)
        {
            if (_visible == Art.Button) return (_Texture(), _Button(tv), BUTTON_W, BUTTON_H);

            if (_visible != Art.Settings) return default;

            return (_Texture(), tv, W, H);
        }
    }

    internal static void Click(GameMenu menu, bool secondary, int width, int height, float mx, float my)
    {
        if (secondary != TouchWindow.Swapped) return;

        var tv = Display.Screens().Tv;
        var (x, y, scale) = ScreenLayout.Fit(width, height);
        if (scale <= 0 || tv.w <= ORIGIN || tv.h <= ORIGIN) return;

        int tx = (int)(((mx - x) / scale - tv.x) * W / tv.w);
        int ty = (int)(((my - y) / scale - tv.y) * H / tv.h);
        var discY = PAGE_TOP + (int)menu.Row * PAGE_STEP + GLOSS;
        if (Math.Abs(tx - DISC_X) <= RADIUS && Math.Abs(ty - discY) <= RADIUS) menu.Key(MenuKey.Accept);
        else menu.ClickTv(tx, ty);
    }
}
