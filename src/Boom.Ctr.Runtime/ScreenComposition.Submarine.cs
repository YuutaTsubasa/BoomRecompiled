namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static readonly Rect WATCH_CROWN = new(373, 6, 9, 8), WATCH_FACE = new(371, 16, 13, 13);
    private static readonly Rect WATCH_LEFT = new(365, 16, 7, 14), WATCH_RIGHT = new(383, 16, 8, 14);
    private static readonly Rect WATCH_BASE = new(370, 29, 15, 6);
    private const int WATCH_EDGE_MIN = 24, WATCH_FACE_MAX = 48, EVERY_PIXEL = 1;

    private static bool _ObserveSubmarine(uint[] top, uint[] bottom, bool stage)
    {
        if (!_SubmarineVisible(top) || stage && (Widen && _ControlsVisible(bottom) || _CrystalGrid(bottom))) return false;

        _lastMap = _lastLevel = _lastMenu = NO_SCENE;
        _scene = ADVENTURE;
        return true;
    }

    private static bool _SubmarineVisible(uint[] top)
    {
        int Bright(Rect area) => Count(top, TOP.W, area, _White, EVERY_PIXEL);

        return Bright(WATCH_CROWN) >= WATCH_EDGE_MIN &&
               Bright(WATCH_FACE) <= WATCH_FACE_MAX &&
               Bright(WATCH_LEFT) >= WATCH_EDGE_MIN && Bright(WATCH_RIGHT) >= WATCH_EDGE_MIN &&
               Bright(WATCH_BASE) >= WATCH_EDGE_MIN &&
               Count(top, TOP.W, TIMER, _White) is >= TIMER_MIN and < TIMER_MAX;
    }
}
