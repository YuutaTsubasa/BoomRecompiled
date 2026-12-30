using SDL;

namespace Boom.Wiiu;

internal static class TvLayout
{
    private const int WIDTH = ScreenLayout.CANVAS_WIDTH, HEIGHT = ScreenLayout.CANVAS_HEIGHT;
    private const int NO_INPUT = 0, HALF_HEIGHT = 360;
    private const int HALF_WIDTH = 640, SIDE_Y = 180, INSET_HEIGHT = 225, INSET_WIDTH = 400;
    private const int INSET_Y = 471, INSET_X = 856;
    private const int FULL = 1, BOTH_EDGES = 2;

    internal static float CameraScale(float width) => WIDTH / Math.Max(WIDTH, width);

    internal static float HudOffset(float x, float y, float width)
    {
        var anchor = WideView.Anchor(x, y, width, HEIGHT);
        return ((anchor.X - x) * BOTH_EDGES + WIDTH - width) / Math.Max(WIDTH, width);
    }

    internal static (int Left, int Right) SourceRange(float width, int sourceWidth)
    {
        if (width >= WIDTH) return (NO_INPUT, sourceWidth);

        var visible = Math.Max(FULL, (int)MathF.Round(sourceWidth * width / WIDTH));
        var left = (sourceWidth - visible) / BOTH_EDGES;
        return (left, left + visible);
    }

    internal static (SDL_Rect Tv, SDL_Rect Pad) Screens(ScreenMode mode, bool expanded)
    {
        var full = new SDL_Rect { w = WIDTH, h = HEIGHT };
        if (expanded) return (full, full);

        return mode switch
        {
            ScreenMode.SideBySide => (new SDL_Rect { y = SIDE_Y, w = HALF_WIDTH, h = HALF_HEIGHT }, new SDL_Rect { x = HALF_WIDTH, y = SIDE_Y, w = HALF_WIDTH, h = HALF_HEIGHT }),
            ScreenMode.Inset => (full, new SDL_Rect { x = INSET_X, y = INSET_Y, w = INSET_WIDTH, h = INSET_HEIGHT }),
            _ => (full, default)
        };
    }

    internal static SDL_Rect Inset(SDL_Rect pad, float width)
    {
        pad.x = Math.Max(NO_INPUT, (int)MathF.Round(width) - (WIDTH - pad.x));
        return pad;
    }

    internal static bool TvAt(float x, float y, int width, int height, ScreenMode mode, bool expanded, bool wide)
    {
        if (expanded || width <= NO_INPUT || height <= NO_INPUT) return false;

        var (tv, pad) = Screens(mode, expanded);
        var view = WideView.Fit(width, height, wide && tv.w == WIDTH);
        if (view.Scale <= NO_INPUT) return false;

        var u = (x - view.X) / view.Scale;
        var v = (y - view.Y) / view.Scale;
        if (view.Width != WIDTH)
        {
            tv.w = (int)MathF.Ceiling(view.Width);
            if (pad.w > NO_INPUT) pad = Inset(pad, view.Width);
        }

        bool Contains(SDL_Rect rect) =>
            u >= rect.x && u < rect.x + rect.w && v >= rect.y && v < rect.y + rect.h;
        return Contains(tv) && !Contains(pad);
    }
}
