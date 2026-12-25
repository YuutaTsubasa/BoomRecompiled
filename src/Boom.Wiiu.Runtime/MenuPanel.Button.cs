using SDL;
using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private const int BUTTON_W = 408, BUTTON_H = 60, BUTTON_Y = 560;
    private const int BUTTON_X = (ScreenLayout.CANVAS_WIDTH - BUTTON_W) / HALVES;
    private const int EDGE = 2, LABEL = 28, MID = 40, ICON = 34, NAME = 222;
    private const int ARROW = 10, ARROW_Y = 27, STROKE = 4;
    private const uint TEAL = 0x00fafa, RIM = 0x1477a2, FACE = 0x072140;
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
            var text = focused ? INK : TEAL;
            _Box(ORIGIN, ORIGIN, BUTTON_W, BUTTON_H, focused ? PAPER : RIM);
            _Box(EDGE, EDGE, BUTTON_W - EDGE * HALVES, BUTTON_H - EDGE * HALVES, focused ? TEAL : FACE);
            if (focused) _Text(ACCEPT, ICON, MID, LABEL, INK, BOLD, true);
            else IndexRange.Apply(ARROW, i =>
            {
                _Box(ICON - ARROW + i, ARROW_Y + i, STROKE, EDGE, TEAL);
                _Box(ICON + ARROW - i, ARROW_Y + i, STROKE, EDGE, TEAL);
            });
            _Text(TITLE, NAME, MID, LABEL, text, BOLD, true);
            SDL_RenderPresent(_renderer);
            _dirty = true;
            _visible = Art.Button;
        }
    }

    internal static (uint Texture, SDL_Rect Target, int Width, int Height) Artwork(bool primary, SDL_Rect tv)
    {
        if (_visible == Art.Hidden) return default;

        lock (GATE)
        {
            if (_visible == Art.Button && tv.w > ORIGIN) return (Texture(sampled: false), _Button(tv), BUTTON_W, BUTTON_H);

            if (_visible != Art.Settings || !primary) return default;

            return (Texture(sampled: false), new SDL_Rect { x = GameMenu.X, y = GameMenu.Y, w = W, h = H }, W, H);
        }
    }
}
