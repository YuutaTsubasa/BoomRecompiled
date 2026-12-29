namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static class CrystalHud
    {
        internal static readonly Layer[] TUNNEL = [
            WIDE,
            new(true, new(26, 0, 206, 240), new(24, 456, 206, 240), Style.Card),
            CRYSTAL[^1]];
        private const int MARGIN = 24;
        internal static readonly Layer[] PAGE = [WIDE,
            new(true, BOTTOM, BOTTOM with { X = ScreenLayout.CANVAS_WIDTH - BOTTOM.W - MARGIN, Y = MARGIN }, Style.Card)];
    }

    private static readonly Rect TUNNEL_FINISH = new(132, 14, 56, 16);
    private static readonly Rect TUNNEL_START = new(98, 210, 124, 16);
    private static readonly Rect TUNNEL_CENTER = new(140, 65, 40, 90);
    private const int FINISH_PIXELS = 30, START_PIXELS = 110, CENTER_PIXELS = 10;

    private static readonly Rect GRID_AREA = new(64, 40, 192, 144);
    private static readonly Rect STATS_ROW = new(0, 46, 320, 64);
    private const int GRID_PIXELS = 560, STATS_PIXELS = 300;
    private const int WATER_RED = 24, WATER_GREEN_MIN = 70, WATER_GREEN_MAX = 110, WATER_BLUE_MIN = 180, WATER_BLUE_MAX = 224;
    private const int LAND_RED_MIN = 190, LAND_RED_MAX = 220, LAND_GREEN = 210, LAND_BLUE = 235;

    private static Layer[]? _CrystalStagePage(uint[] bottom, bool activeControls)
    {
        if (_TunnelTrack(bottom)) return CrystalHud.TUNNEL;

        if (Count(bottom, BOTTOM.W, GRID_AREA, _MapFill, COARSE) >= GRID_PIXELS) return CrystalHud.PAGE;

        if (Count(bottom, BOTTOM.W, SIGN, _Wood, COARSE) < SIGN_THRESHOLD) return null;

        return activeControls || Count(bottom, BOTTOM.W, STATS_ROW, _Blue, COARSE) >= STATS_PIXELS ? CrystalHud.PAGE : null;
    }

    private static bool _MapFill(uint p) =>
        _Red(p) < WATER_RED && _Green(p) is >= WATER_GREEN_MIN and <= WATER_GREEN_MAX && _BlueChannel(p) is >= WATER_BLUE_MIN and <= WATER_BLUE_MAX ||
        _Red(p) is >= LAND_RED_MIN and <= LAND_RED_MAX && _Green(p) > LAND_GREEN && _BlueChannel(p) > LAND_BLUE;

    private static bool _TunnelTrack(uint[] bottom) =>
        Count(bottom, BOTTOM.W, TUNNEL_FINISH, _White) >= FINISH_PIXELS &&
        Count(bottom, BOTTOM.W, TUNNEL_START, _White) >= START_PIXELS &&
        Count(bottom, BOTTOM.W, TUNNEL_CENTER, _White) < CENTER_PIXELS;
}
