namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static class RaceLayout
    {
        internal const int LEFT = 938, TRACK_Y = 60, PORTRAIT_SIZE = 48, HEAD_SIZE = 60;
        internal const int PLAYER_STEM = 62, RIVAL_STEM = 115, RIVAL_HEAD = 118, RIVAL_Y = 108;
        internal static readonly Layer LANES = new(true, new(5, 64, 310, 49), new(LEFT + 5, TRACK_Y, 310, 49), Style.Tile);
        internal static readonly Layer[] STRIP = [WIDE, LANES, CRYSTAL[^1]];
        internal static Layer[] Track = STRIP;
        internal static (int X, long Frame) Player = (NO_MASK, NO_SCENE), Rival = (NO_MASK, NO_SCENE);
        internal const int HUD_HEIGHT = 40, FINISH_X = 297, FINISH_TIMEOUT = 900;
        internal static uint[] Display = [], Hud = [];
        internal static readonly int[] HEAD_ROWS = Enumerable.Range(EMPTY, HEAD_SIZE).ToArray();
        internal static bool HeroReady, RivalReady;
        internal static readonly int[] ROWS = Enumerable.Range(EMPTY, HUD_HEIGHT).ToArray();
        internal static long Finish = NO_SCENE, Results = NO_SCENE;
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

    private static (int X, long Frame) _Marker(uint[] bottom, int y, long frame, (int X, long Frame) previous)
    {
        const int light = 128, stemWidth = 6, margin = 12;
        static bool Lit(uint p) => _Red(p) > light || _Green(p) > light || _BlueChannel(p) > light;
        int offset = y * BOTTOM.W;
        int width = BOTTOM.W - margin * PORTRAIT_SCALE;
        int first = Array.FindIndex(bottom, offset + margin, width, Lit);
        int last = Array.FindLastIndex(bottom, offset + margin + width - 1, width, Lit);
        if (first >= EMPTY && last - first <= stemWidth) return ((first + last + 1) / PORTRAIT_SCALE - offset, frame);

        return _scene == RaceLayout.Track && frame - previous.Frame is >= EMPTY and <= STAGE_LINGER
            ? previous : (NO_MASK, NO_SCENE);
    }

    private static void _PortraitTile(uint[] bottom, int x, int y, ref bool ready)
    {
        const int head = RaceLayout.HEAD_SIZE, radius = head / PORTRAIT_SCALE;
        if (x < radius || x > BOTTOM.W - radius)
        {
            if (!ready) Array.Copy(bottom, y * BOTTOM.W, RaceLayout.Hud, y * BOTTOM.W, head * BOTTOM.W);
            return;
        }

        Array.ForEach(RaceLayout.HEAD_ROWS, row =>
        {
            int start = (y + row) * BOTTOM.W;
            Array.Copy(bottom, start + x - radius, RaceLayout.Hud, start, head);
        });
        ready = true;
    }

    private static Layer _Racer(int x, int sourceY, int y, bool ready)
    {
        const int radius = RaceLayout.HEAD_SIZE / PORTRAIT_SCALE, size = RaceLayout.PORTRAIT_SIZE;
        int half = ready ? radius : Math.Min(x, BOTTOM.W - x);
        int side = half * PORTRAIT_SCALE;
        return new(true, new(ready ? EMPTY : x - half, sourceY + radius - half, side, side),
            new(RaceLayout.LEFT + x - size / PORTRAIT_SCALE, y, size, size), Style.Round);
    }

    private static Layer[] _RaceHud(uint[] top, uint[] bottom, long frame)
    {
        var player = _Marker(bottom, RaceLayout.PLAYER_STEM, frame, RaceLayout.Player);
        var rival = _Marker(bottom, RaceLayout.RIVAL_STEM, frame, RaceLayout.Rival);
        if (rival.X < RaceLayout.FINISH_X) RaceLayout.Finish = NO_SCENE;
        else if (_StageVisible(top))
        {
            _RememberCounters(top);
            RaceLayout.Finish = frame;
        }

        if (RaceLayout.Hud.Length == EMPTY) RaceLayout.Hud = new uint[BOTTOM.W * BOTTOM.H];
        if (_scene != RaceLayout.Track) RaceLayout.HeroReady = RaceLayout.RivalReady = false;
        if (player.Frame == frame) _PortraitTile(bottom, player.X, EMPTY, ref RaceLayout.HeroReady);
        if (rival.Frame == frame) _PortraitTile(bottom, rival.X, RaceLayout.RIVAL_HEAD, ref RaceLayout.RivalReady);
        bool moved = _scene != RaceLayout.Track || player.X != RaceLayout.Player.X || rival.X != RaceLayout.Rival.X;
        (RaceLayout.Player, RaceLayout.Rival) = (player, rival);
        if (!moved) return RaceLayout.Track;

        if (player.X < EMPTY && rival.X < EMPTY)
        {
            RaceLayout.Track = RaceLayout.STRIP;
            return RaceLayout.Track;
        }

        const int playerY = 12;
        List<Layer> layers = [WIDE, RaceLayout.LANES];
        if (player.X >= EMPTY) layers.Add(_Racer(player.X, EMPTY, playerY, RaceLayout.HeroReady));
        if (rival.X >= EMPTY) layers.Add(_Racer(rival.X, RaceLayout.RIVAL_HEAD, RaceLayout.RIVAL_Y, RaceLayout.RivalReady));
        RaceLayout.Track = [.. layers, CRYSTAL[^1]];
        return RaceLayout.Track;
    }

    private static void _RememberCounters(uint[] top)
    {
        if (RaceLayout.Display.Length == EMPTY) RaceLayout.Display = new uint[BOTTOM.W * BOTTOM.H];

        Array.ForEach(RaceLayout.ROWS, y => Array.Copy(top, y * TOP.W, RaceLayout.Display, y * BOTTOM.W, BOTTOM.W));
    }

    internal static uint[] DisplayBottom(uint[] bottom)
    {
        if (Current == RaceLayout.Track)
        {
            int lanes = RaceLayout.LANES.Source.Y * BOTTOM.W;
            int button = CRYSTAL[^1].Source.Y * BOTTOM.W;
            Array.Copy(bottom, lanes, RaceLayout.Hud, lanes, RaceLayout.LANES.Source.H * BOTTOM.W);
            Array.Copy(bottom, button, RaceLayout.Hud, button, bottom.Length - button);
            return RaceLayout.Hud;
        }

        if (Current != RaceLayout.SUMMARY) return bottom;

        int start = RaceLayout.HUD_HEIGHT * BOTTOM.W;
        Array.Copy(bottom, start, RaceLayout.Display, start, bottom.Length - start);
        return RaceLayout.Display;
    }

    private static Layer[]? _AfterResults(uint[] top, uint[] bottom, long frame)
    {
        if (RaceLayout.Results == NO_SCENE) return null;

        bool leaving = _scene == RaceLayout.SUMMARY || _scene == RaceLayout.RETRY || _scene == RaceLayout.RESULTS ||
                       _scene == LOADING || _scene == TRANSITION;
        if (leaving && frame - RaceLayout.Results is >= EMPTY and <= RaceLayout.FINISH_TIMEOUT &&
            !_CrystalOverworld(top) && !_StageVisible(top))
            return _LoadingCard(bottom) ? LOADING : TRANSITION;

        RaceLayout.Results = NO_SCENE;
        return null;
    }

    private static Layer[]? _CrystalResults(uint[] top, uint[] bottom, long frame)
    {
        if (!_ResultsHeading(top)) return null;

        if (_StageVisible(top) && _CrystalGrid(bottom)) return null;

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
