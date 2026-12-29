namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static class RaceLayout
    {
        internal const int LEFT = 938, TRACK_Y = 60, PORTRAIT_SIZE = 48, HEAD_SIZE = 60;
        internal const int PLAYER_ROW = 77, RIVAL_ROW = 99, RIVAL_HEAD = 118, RIVAL_Y = 108;
        internal static readonly Layer LANES = new(true, new(5, 64, 310, 49), new(LEFT + 5, TRACK_Y, 310, 49), Style.Tile);
        internal static readonly Layer[] STRIP = [WIDE, LANES, CRYSTAL[^1]];
        internal static Layer[] Track = STRIP;
        internal const int HUD_HEIGHT = 40, FINISH_X = 297, FINISH_TIMEOUT = 900;
        internal static uint[] Display = [];
        internal static readonly int[] ROWS = Enumerable.Range(EMPTY, HUD_HEIGHT).ToArray();
        internal static long Finish = NO_SCENE;
        internal static readonly Layer[] RETRY = [
            BACKDROP, PANORAMA, new(true, new(0, 168, 320, 72), new(48, 611, 432, 97), Style.Card)];
        internal static readonly Layer[] SUMMARY = [
            BACKDROP, PANORAMA,
            new(true, new(0, 0, 144, HUD_HEIGHT), new(48, 523, 272, 76), Style.Card),
            new(true, new(174, 0, 52, 18), new(332, 535, 148, 52), Style.Card), RETRY[^1]];
        internal static readonly Layer[] RESULTS = [
            BACKDROP, PANORAMA, new(true, BOTTOM, new(48, 384, 432, 324), Style.Card)];
    }

    private static readonly Rect UPPER_RAIL = new(40, 66, 240, 1), MIDDLE_RAIL = new(40, 88, 240, 1);
    private static readonly Rect LOWER_RAIL = new(40, 110, 240, 1), FINISH_LINE = new(294, 64, 12, 48);
    private static readonly Rect RACE_LANE = new(40, 74, 240, 1);
    private const int RAIL_SAMPLES = 52, LANE_SAMPLES = 88, FLAG_SAMPLES = 12;
    private static readonly Rect RESULT_ARROWS = new(8, 10, 42, 34), RESULT_TITLE = new(56, 10, 90, 26);
    private static readonly Rect RESULT_BAND = new(56, 40, 66, 16);
    private const int ARROW_SAMPLES = 32, TITLE_SAMPLES = 90, BAND_SAMPLES = 250;

    private static bool _RaceOverlay(Layer[] layers) =>
        layers == RaceLayout.Track || layers == RaceLayout.STRIP || layers == RaceLayout.SUMMARY;

    private static bool _RaceTrack(uint[] bottom)
    {
        int Bright(Rect area) => Count(bottom, BOTTOM.W, area, _White);
        return Bright(MIDDLE_RAIL) >= RAIL_SAMPLES && Bright(UPPER_RAIL) >= RAIL_SAMPLES &&
               Bright(LOWER_RAIL) >= RAIL_SAMPLES && Bright(FINISH_LINE) >= FLAG_SAMPLES &&
               Count(bottom, BOTTOM.W, RACE_LANE, static p => !BitHelper.HasAny(p, DARK_MASK)) >= LANE_SAMPLES;
    }

    private static int _Marker(uint[] bottom, int y, Predicate<uint> match)
    {
        int offset = y * BOTTOM.W;
        int first = Array.FindIndex(bottom, offset, BOTTOM.W, match);
        if (first < EMPTY) return NO_MASK;

        int last = Array.FindLastIndex(bottom, offset + BOTTOM.W - 1, BOTTOM.W, match);
        return (first + last + 1) / PORTRAIT_SCALE - offset;
    }

    private static Layer _Racer(int x, int sourceY, int y)
    {
        const int head = RaceLayout.HEAD_SIZE, size = RaceLayout.PORTRAIT_SIZE;
        int left = Math.Clamp(x - head / PORTRAIT_SCALE, EMPTY, BOTTOM.W - head);
        return new(true, new(left, sourceY, head, head),
            new(RaceLayout.LEFT + x - size / PORTRAIT_SCALE, y, size, size), Style.Round);
    }

    private static Layer[] _RaceHud(uint[] top, uint[] bottom, long frame)
    {
        int player = _Marker(bottom, RaceLayout.PLAYER_ROW, _Blue);
        int rival = _Marker(bottom, RaceLayout.RIVAL_ROW, _Gold);
        if (rival < RaceLayout.FINISH_X) RaceLayout.Finish = NO_SCENE;
        else if (_StageVisible(top))
        {
            _RememberCounters(top);
            RaceLayout.Finish = frame;
        }

        if (player < EMPTY || rival < EMPTY) return RaceLayout.STRIP;

        const int playerY = 12, playerIndex = 2, rivalIndex = 3;
        var hero = _Racer(player, EMPTY, playerY);
        var opponent = _Racer(rival, RaceLayout.RIVAL_HEAD, RaceLayout.RIVAL_Y);
        var track = RaceLayout.Track;
        if (track == RaceLayout.STRIP || track[playerIndex] != hero || track[rivalIndex] != opponent)
            RaceLayout.Track = [WIDE, RaceLayout.LANES, hero, opponent, CRYSTAL[^1]];

        return RaceLayout.Track;
    }

    private static void _RememberCounters(uint[] top)
    {
        if (RaceLayout.Display.Length == EMPTY) RaceLayout.Display = new uint[BOTTOM.W * BOTTOM.H];

        Array.ForEach(RaceLayout.ROWS, y => Array.Copy(top, y * TOP.W, RaceLayout.Display, y * BOTTOM.W, BOTTOM.W));
    }

    internal static uint[] DisplayBottom(uint[] bottom)
    {
        if (Current != RaceLayout.SUMMARY) return bottom;

        int start = RaceLayout.HUD_HEIGHT * BOTTOM.W;
        Array.Copy(bottom, start, RaceLayout.Display, start, bottom.Length - start);
        return RaceLayout.Display;
    }

    private static Layer[]? _CrystalResults(uint[] top, uint[] bottom, long frame)
    {
        if (!_ResultsHeading(top)) return null;

        if (Count(bottom, BOTTOM.W, GRID, _Blue, COARSE) >= GRID_BLUE ||
            Count(bottom, BOTTOM.W, GRID, _White) >= TEXT_PIXELS)
        {
            RaceLayout.Finish = NO_SCENE;
            return RaceLayout.RESULTS;
        }

        if (Count(bottom, BOTTOM.W, EXIT, _Blue) <= EXIT_BLUE_MIN) return null;

        bool recent = RaceLayout.Finish >= EMPTY && frame - RaceLayout.Finish is >= EMPTY and <= RaceLayout.FINISH_TIMEOUT;
        return recent || _scene == RaceLayout.SUMMARY ? RaceLayout.SUMMARY : RaceLayout.RETRY;
    }

    private static bool _ResultsHeading(uint[] top) =>
        Count(top, TOP.W, RESULT_BAND, static p => !BitHelper.HasAny(p, DARK_MASK)) >= BAND_SAMPLES &&
        Count(top, TOP.W, RESULT_ARROWS, _White) >= ARROW_SAMPLES &&
        Count(top, TOP.W, RESULT_TITLE, _White) >= TITLE_SAMPLES;
}
