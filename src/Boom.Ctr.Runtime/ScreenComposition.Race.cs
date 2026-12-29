namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static class RaceLayout
    {
        internal static readonly Layer[] TRACK = [
            WIDE, new(true, new(0, 0, 320, 180), new(504, 559, 272, 153), Style.Card), CRYSTAL[^1]];
        internal static readonly Layer[] RETRY = [
            BACKDROP, PANORAMA, new(true, new(0, 168, 320, 72), new(48, 611, 432, 97), Style.Card)];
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

    private static bool _RaceTrack(uint[] bottom)
    {
        int Bright(Rect area) => Count(bottom, BOTTOM.W, area, _White);
        return Bright(MIDDLE_RAIL) >= RAIL_SAMPLES && Bright(UPPER_RAIL) >= RAIL_SAMPLES &&
               Bright(LOWER_RAIL) >= RAIL_SAMPLES && Bright(FINISH_LINE) >= FLAG_SAMPLES &&
               Count(bottom, BOTTOM.W, RACE_LANE, static p => !BitHelper.HasAny(p, DARK_MASK)) >= LANE_SAMPLES;
    }

    private static Layer[]? _CrystalResults(uint[] top, uint[] bottom)
    {
        if (!_ResultsHeading(top)) return null;

        if (Count(bottom, BOTTOM.W, GRID, _Blue, COARSE) >= GRID_BLUE) return RaceLayout.RESULTS;

        return Count(bottom, BOTTOM.W, EXIT, _Blue) > EXIT_BLUE_MIN ? RaceLayout.RETRY : null;
    }

    private static bool _ResultsHeading(uint[] top) =>
        Count(top, TOP.W, RESULT_BAND, static p => !BitHelper.HasAny(p, DARK_MASK)) >= BAND_SAMPLES &&
        Count(top, TOP.W, RESULT_ARROWS, _White) >= ARROW_SAMPLES &&
        Count(top, TOP.W, RESULT_TITLE, _White) >= TITLE_SAMPLES;
}
