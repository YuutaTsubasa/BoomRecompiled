namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    internal static bool InTunnel => !FireAndIce && _scene == StageHud.TUNNEL;

    private static class StageHud
    {
        private const int MARGIN = 24;
        private static readonly int BOTTOM_Y = ScreenLayout.CANVAS_HEIGHT - BOTTOM.H - MARGIN;
        private static readonly Rect TRACK = new(26, 0, 206, BOTTOM.H);
        internal static readonly Layer[] TUNNEL = [
            WIDE,
            new(true, TRACK, TRACK with { X = MARGIN, Y = BOTTOM_Y }, Style.Card),
            CRYSTAL[^1]];
        internal static readonly Layer[] CRYSTAL_PAGE = _Page(MARGIN);
        internal static readonly Layer[] FIRE_PAGE = _Page(BOTTOM_Y);
        private static readonly Rect DIALOG = new(320, 120, 640, 480);
        internal static readonly Layer[] FIRE_DIALOG = [WIDE, new(true, BOTTOM, DIALOG, Style.Card)];

        private static Layer[] _Page(int y) => [WIDE,
            new(true, BOTTOM, BOTTOM with { X = ScreenLayout.CANVAS_WIDTH - BOTTOM.W - MARGIN, Y = y }, Style.Card)];
    }

    private static readonly Rect TUNNEL_FINISH = new(132, 14, 56, 16);
    private static readonly Rect TUNNEL_START = new(98, 210, 124, 16);
    private static readonly Rect TUNNEL_CENTER = new(140, 65, 40, 90);
    private static readonly Rect TUNNEL_LEFT_RAIL = new(108, 116, 20, 42);
    private static readonly Rect TUNNEL_RIGHT_RAIL = new(192, 116, 20, 42);
    private const int FAINT_FINISH_PIXELS = 10, TUNNEL_RAIL_PIXELS = 12;
    private const int FINISH_PIXELS = 30, START_PIXELS = 110, CENTER_PIXELS = 10;
    private const int RETRY_FRAMES = 120, WIPE_SAMPLE_STEP = 8, WIPE_FRACTION = 4;
    private const uint RGB_MASK = 0xffffff;

    private static readonly Rect GRID_AREA = new(64, 40, 192, 144);
    private static readonly Rect STATS_ROW = new(0, 46, 320, 64);
    private const int GRID_PIXELS = 560, STATS_PIXELS = 300;
    private const int WATER_RED = 24, WATER_GREEN_MIN = 70, WATER_GREEN_MAX = 110, WATER_BLUE_MIN = 180, WATER_BLUE_MAX = 224;
    private const int LAND_RED_MIN = 190, LAND_RED_MAX = 220, LAND_GREEN = 210, LAND_BLUE = 235;

    private static readonly Rect PAN_ICON = new(8, 8, 40, 40);
    private static readonly Rect MAP_TOGGLE = new(46, 212, 24, 24), ITEMS_TOGGLE = new(250, 212, 24, 24);
    private const int PAN_PIXELS = 90, PAN_DARK_PIXELS = 80, TOGGLE_PIXELS = 32;

    private static bool _ToggleColor(uint pixel) => _Blue(pixel) || _White(pixel);

    private static bool _FireMapVisible(uint[] bottom) =>
        Count(bottom, BOTTOM.W, PAN_ICON, _White) >= PAN_PIXELS &&
        Count(bottom, BOTTOM.W, PAN_ICON, static p => !BitHelper.HasAny(p, DARK_MASK)) >= PAN_DARK_PIXELS &&
        Count(bottom, BOTTOM.W, MAP_TOGGLE, _ToggleColor) >= TOGGLE_PIXELS &&
        Count(bottom, BOTTOM.W, ITEMS_TOGGLE, _ToggleColor) >= TOGGLE_PIXELS;

    private static Layer[]? _StagePage(uint[] bottom, bool activeControls)
    {
        if (FireAndIce) return _FireMapVisible(bottom) ? StageHud.FIRE_PAGE : null;

        if (_CrystalGrid(bottom)) return StageHud.CRYSTAL_PAGE;

        if (Count(bottom, BOTTOM.W, SIGN, _Wood, COARSE) < SIGN_THRESHOLD) return null;

        return activeControls || Count(bottom, BOTTOM.W, STATS_ROW, _Blue, COARSE) >= STATS_PIXELS ? StageHud.CRYSTAL_PAGE : null;
    }

    private static bool _CrystalGrid(uint[] bottom) => Count(bottom, BOTTOM.W, GRID_AREA, _MapFill, COARSE) >= GRID_PIXELS;

    private static bool _MapFill(uint p) =>
        _Red(p) < WATER_RED && _Green(p) is >= WATER_GREEN_MIN and <= WATER_GREEN_MAX && _BlueChannel(p) is >= WATER_BLUE_MIN and <= WATER_BLUE_MAX ||
        _Red(p) is >= LAND_RED_MIN and <= LAND_RED_MAX && _Green(p) > LAND_GREEN && _BlueChannel(p) > LAND_BLUE;

    private static bool _ClosingWipe(uint[] top, uint[] bottom) =>
        _BlackWipe(top, TOP) && _BlackWipe(bottom, BOTTOM);

    private static bool _BlackWipe(uint[] pixels, Rect screen)
    {
        var samples = _Samples(screen.W, WIPE_SAMPLE_STEP) * _Samples(screen.H, WIPE_SAMPLE_STEP);
        return Count(pixels, screen.W, screen, static p => !BitHelper.HasAny(p, RGB_MASK), WIPE_SAMPLE_STEP) >= samples / WIPE_FRACTION;
    }

    private static bool _ObserveTunnel(uint[] top, uint[] bottom, bool stage, long frame)
    {
        var inTunnel = _scene == StageHud.TUNNEL;
        if (!stage && !inTunnel) return false;

        if (!_TunnelTrack(bottom))
            return inTunnel && !stage && frame - _lastLevel is >= EMPTY and <= RETRY_FRAMES &&
                _ClosingWipe(top, bottom);

        _lastLevel = frame;
        _scene = StageHud.TUNNEL;
        return true;
    }

    private static bool _TunnelTrack(uint[] bottom)
    {
        var finish = Count(bottom, BOTTOM.W, TUNNEL_FINISH, _White);
        if (finish < FAINT_FINISH_PIXELS || Count(bottom, BOTTOM.W, TUNNEL_START, _White) < START_PIXELS ||
            Count(bottom, BOTTOM.W, TUNNEL_CENTER, _White) >= CENTER_PIXELS) return false;

        var track = finish >= FINISH_PIXELS ||
            Count(bottom, BOTTOM.W, TUNNEL_LEFT_RAIL, _White) >= TUNNEL_RAIL_PIXELS &&
            Count(bottom, BOTTOM.W, TUNNEL_RIGHT_RAIL, _White) >= TUNNEL_RAIL_PIXELS;
        return track && !_CrystalGrid(bottom);
    }
}
