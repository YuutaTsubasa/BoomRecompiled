using Boom.Ctr;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private const int W = 320, H = 240;
    private const int BADGE = 52, BADGE_TOP = 183, VALUE_CENTER = 202;

    internal static void Hide() => ScreenComposition.Settings = null;

    internal static void Update(GameMenu menu) => Display.DrawSettings(menu);

    internal static void Click(GameMenu menu, bool secondary, int width, int height, float mx, float my)
    {
        var lower = secondary != (TouchWindow.Swapped && !ScreenComposition.Expand);
        var layers = lower ? ScreenComposition.LOWER : ScreenComposition.Current;
        var (x, y, scale) = ScreenComposition.Fit(width, height, layers);
        if (scale <= 0 || !ScreenComposition.Map((mx - x) / scale, (my - y) / scale, out var tx, out var ty, lower)) return;

        if (ty >= BADGE_TOP && tx >= W - BADGE) { menu.Key(MenuKey.Back); return; }

        if (ty >= BADGE_TOP && tx < BADGE) { menu.Key(MenuKey.Accept); return; }

        if (!PauseRows.Hit(ScreenComposition.FireAndIce, tx, ty, out var row)) return;

        menu.Click((MenuRow)row, tx < VALUE_CENTER);
    }
}
