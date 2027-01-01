using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalRaceTests
{
    private const int WIDTH = 400, TOUCH_WIDTH = 320, HEIGHT = 240;
    private const uint WHITE = 0xffffff, BLUE = 0x0055ff, BLACK = 0;
    private static readonly Screens.Rect TRACK = new(5, 64, 310, 49);
    private static readonly Screens.Rect FLAG = new(294, 64, 12, 48);
    private static readonly Screens.Rect RETRY = new(0, 168, 320, 72);
    private static readonly Screens.Rect ARROW = new(12, 14, 20, 16), TITLE = new(62, 14, 52, 12);
    private static readonly Screens.Rect EXIT = new(264, 190, 52, 46), STAT = new(64, 46, 162, 34);
    private static readonly Screens.Rect PLAYER = new(93, 61, 3, 3), RIVAL = new(300, 114, 3, 3);
    private static readonly Screens.Rect RINGS = new(8, 8, 16, 12), CLOCK = new(188, 4, 12, 8);
    private static readonly Screens.Rect RESULTS = new(48, 384, 432, 324);
    private static readonly Screens.Rect STAGE_MAP = new(936, 24, TOUCH_WIDTH, HEIGHT);
    private const uint MAP_WATER = 0x005acb, GOLD = 0xffcc00;

    private static readonly Screens.Rect HERO_CROP = new(0, 12, 36, 36);
    private static readonly Screens.Rect RIVAL_CROP = new(0, 130, 36, 36);
    private static readonly Screens.Rect HERO_TILE = new(0, 0, 60, 60);
    private static readonly Screens.Rect RIVAL_TILE = new(0, 118, 60, 60);
    private static readonly Screens.Rect MAP_TITLE = new(104, 12, 100, 16);
    private static readonly Screens.Rect CANYON = new(40, 84, 240, 48);
    private static readonly Screens.Rect LOADING = new(200, 30, 880, 660);
    private static readonly Screens.Rect SUNLIGHT = new(96, 24, 206, 84);
    private static readonly Screens.Rect ROCKS = new(35, 104, 330, 55);

    internal static void RaceAndResults()
    {
        const int start = 5000, timeout = 60;
        var saved = (Screens.Mode, Screens.FireAndIce, Screens.ViewWidth);
        var top = new uint[WIDTH * HEIGHT];
        var bottom = new uint[TOUCH_WIDTH * HEIGHT];
        long frame = start;
        try
        {
            Screens.Mode = ScreenMode.Single;
            Screens.FireAndIce = false;
            _Track(top, bottom, ref frame);
            _Portraits(top, bottom, ref frame);
            frame += timeout;
            _ClippedHeads(top, bottom, ref frame);
            Array.Clear(bottom);
            frame += timeout;
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Widen);
            _AncientCity(top, bottom, ref frame);
            _Results(top, bottom, ref frame);
            _RaceSummary(top, bottom, ref frame);
            _Leave(top, bottom, ref frame);
        }
        finally
        {
            (Screens.Mode, Screens.FireAndIce, Screens.ViewWidth) = saved;
        }
    }

    private static void _Track(uint[] top, uint[] bottom, ref long frame)
    {
        const int upper = 66, middle = 88, lower = 110, left = 40, length = 240;
        const int ultrawide = 1680, rightMargin = 27, buttonX = 1602, buttonY = 651;
        const int statsX = 281, statsY = 209, panel = 1;
        Array.ForEach(new[] { upper, middle, lower }, y => Array.Fill(bottom, WHITE, y * TOUCH_WIDTH + left, length));
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Widen);
        _Paint(bottom, TOUCH_WIDTH, FLAG, WHITE);
        Screens.FireAndIce = true;
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Widen);
        Screens.FireAndIce = false;
        Screens.ViewWidth = ultrawide;
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        var track = Screens.Current[panel];
        Equal(TRACK, track.Source);
        var position = Screens.Destination(track, Screens.Current);
        Equal(ultrawide - rightMargin, position.X + position.W);
        Equal(true, Screens.Map(buttonX, buttonY, out var x, out var y));
        Equal((statsX, statsY), ((int)x, (int)y));
        Screens.Mode = ScreenMode.SideBySide;
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Current.Contains(track));
        Screens.Mode = ScreenMode.Single;
        Screens.Observe(top, bottom, frame++);
        Equal(track, Screens.Current[panel]);
    }

    private static void _Portraits(uint[] top, uint[] bottom, ref long frame)
    {
        const int player = 2, rival = 3, start = 18, left = 938, half = 24, timeout = 12;
        const uint red = 0xc80901;
        var hero = PLAYER with { X = start - 1 };
        var opponent = RIVAL with { X = start - 1 };
        _Paint(bottom, TOUCH_WIDTH, hero, BLUE);
        _Paint(bottom, TOUCH_WIDTH, opponent, red);
        Screens.Observe(top, bottom, frame++);
        var first = Screens.Current;
        Equal(HERO_CROP, first[player].Source);
        Equal(RIVAL_CROP, first[rival].Source);
        Equal(left + start, first[player].Destination.X + half);
        Equal(left + start, first[rival].Destination.X + half);
        _Paint(bottom, TOUCH_WIDTH, opponent, BLACK);
        Screens.Observe(top, bottom, frame++);
        Equal(true, ReferenceEquals(first, Screens.Current));
        frame += timeout;
        Screens.Observe(top, bottom, frame++);
        Equal(first[player], Screens.Current[player]);
        Equal(first[^1], Screens.Current[^1]);
        Equal(first.Length - 1, Screens.Current.Length);
        _Paint(bottom, TOUCH_WIDTH, RIVAL, BLUE);
        Screens.Observe(top, bottom, frame++);
        var finish = Screens.Current[rival];
        Equal(Screens.Style.Round, finish.Style);
        Equal(TOUCH_WIDTH, finish.Source.X + finish.Source.W);
        Equal(left + RIVAL.X + 1, finish.Destination.X + half);
    }

    private static void _ClippedHeads(uint[] top, uint[] bottom, ref long frame)
    {
        const int hero = 2, rival = 3, center = 80, half = 30, lower = 148, start = 18;
        const uint red = 0xc80801;
        Array.Clear(bottom);
        _Track(top, bottom, ref frame);
        var first = PLAYER with { X = center - 1 };
        var second = RIVAL with { X = center - 1 };
        _Paint(bottom, TOUCH_WIDTH, first, BLUE);
        _Paint(bottom, TOUCH_WIDTH, second, red);
        bottom[half * TOUCH_WIDTH + center] = BLUE;
        bottom[lower * TOUCH_WIDTH + center] = red;
        Screens.Observe(top, bottom, frame++);
        bottom[half * TOUCH_WIDTH + center] = BLACK;
        bottom[lower * TOUCH_WIDTH + center] = BLACK;
        _Paint(bottom, TOUCH_WIDTH, first, BLACK);
        _Paint(bottom, TOUCH_WIDTH, second, BLACK);
        _Paint(bottom, TOUCH_WIDTH, first with { X = start - 1 }, BLUE);
        _Paint(bottom, TOUCH_WIDTH, RIVAL, red);
        Screens.Observe(top, bottom, frame++);
        Equal(HERO_TILE, Screens.Current[hero].Source);
        Equal(RIVAL_TILE, Screens.Current[rival].Source);
        var display = Screens.DisplayBottom(bottom);
        Equal(BLUE, display[half * TOUCH_WIDTH + half]);
        Equal(red, display[lower * TOUCH_WIDTH + half]);
        Equal(BLACK, bottom[lower * TOUCH_WIDTH + half]);
        Equal(WHITE, display[FLAG.Y * TOUCH_WIDTH + FLAG.X]);
    }

    private static void _AncientCity(uint[] top, uint[] bottom, ref long frame)
    {
        _Paint(top, WIDTH, RINGS, GOLD);
        _Paint(top, WIDTH, CLOCK, WHITE);
        Array.Fill(bottom, MAP_WATER);
        Screens.Observe(top, bottom, frame++);
        Equal(STAGE_MAP, Screens.Current[^1].Destination);
        _Paint(top, WIDTH, ARROW, WHITE);
        _Paint(top, WIDTH, TITLE, WHITE);
        Screens.Observe(top, bottom, frame++);
        Equal(STAGE_MAP, Screens.Current[^1].Destination);
        Equal(true, Screens.Widen);
        Array.Clear(top);
        Array.Clear(bottom);
    }

    private static void _Results(uint[] top, uint[] bottom, ref long frame)
    {
        const int replayX = 102, exitX = 426, row = 665;
        const int left = 40, right = 280, buttonY = 208;
        _Paint(top, WIDTH, ARROW, WHITE);
        _Paint(top, WIDTH, TITLE, WHITE);
        _Paint(bottom, TOUCH_WIDTH, EXIT, BLUE);
        Screens.Observe(top, bottom, frame++);
        Equal(RETRY, Screens.Current[^1].Source);
        _Touch(replayX, row, left, buttonY);
        _Touch(exitX, row, right, buttonY);
        _Paint(bottom, TOUCH_WIDTH, STAT, BLUE);
        Screens.Observe(top, bottom, frame++);
        Equal(RESULTS, Screens.Current[^1].Destination);
        _Touch(exitX, row, right, buttonY);
        Screens.FireAndIce = true;
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Current[^1].Destination == RESULTS);
        Screens.FireAndIce = false;
        Array.Fill(top, BLACK);
        Screens.Observe(top, bottom, frame);
        Equal(false, Screens.Current[^1].Destination == RESULTS);
    }

    private static void _RaceSummary(uint[] top, uint[] bottom, ref long frame)
    {
        const int player = 2, rival = 3, timer = 6 * WIDTH + 190, ring = 12 * WIDTH + 10;
        const int timerCopy = 6 * TOUCH_WIDTH + 190, ringCopy = 12 * TOUCH_WIDTH + 10;
        const int statX = 180, statY = 554, exitX = 426, exitY = 665, nativeX = 280, nativeY = 208;
        Array.Clear(bottom);
        _Track(top, bottom, ref frame);
        _Paint(bottom, TOUCH_WIDTH, PLAYER, BLUE);
        _Paint(bottom, TOUCH_WIDTH, RIVAL, GOLD);
        _Paint(top, WIDTH, RINGS, GOLD);
        _Paint(top, WIDTH, CLOCK, WHITE);
        Screens.Observe(top, bottom, frame++);
        Equal(Screens.Style.Round, Screens.Current[player].Style);
        Equal(true, Screens.Current[player].Destination.X < Screens.Current[rival].Destination.X);
        Equal(GOLD, top[ring]);
        Equal(WHITE, top[timer]);
        Array.Clear(top);
        Array.Clear(bottom);
        _Paint(top, WIDTH, ARROW, WHITE);
        _Paint(top, WIDTH, TITLE, WHITE);
        _Paint(bottom, TOUCH_WIDTH, EXIT, BLUE);
        Screens.Observe(top, bottom, frame++);
        var display = Screens.DisplayBottom(bottom);
        Equal(GOLD, display[ringCopy]);
        Equal(WHITE, display[timerCopy]);
        Equal(BLACK, bottom[ringCopy]);
        Equal(false, Screens.Map(statX, statY, out _, out _));
        _Touch(exitX, exitY, nativeX, nativeY);
        Array.Clear(top);
        Array.Clear(bottom);
        _Track(top, bottom, ref frame);
        Array.Clear(bottom);
        _Paint(top, WIDTH, ARROW, WHITE);
        _Paint(top, WIDTH, TITLE, WHITE);
        _Paint(bottom, TOUCH_WIDTH, EXIT, BLUE);
        Screens.Observe(top, bottom, frame++);
        Equal(true, ReferenceEquals(bottom, Screens.DisplayBottom(bottom)));
        _Paint(bottom, TOUCH_WIDTH, STAT, WHITE);
        Screens.Observe(top, bottom, frame++);
        Equal(RESULTS, Screens.Current[^1].Destination);
        Equal(true, ReferenceEquals(bottom, Screens.DisplayBottom(bottom)));
        _Paint(bottom, TOUCH_WIDTH, STAT, BLACK);
        Screens.Observe(top, bottom, frame++);
        Equal(true, ReferenceEquals(bottom, Screens.DisplayBottom(bottom)));
    }

    private static void _Leave(uint[] top, uint[] bottom, ref long frame)
    {
        const int wipe = 88, landing = 420, timeout = 950;
        const uint orange = 0xffa600, red = 0xe02010;
        Array.Clear(top);
        Array.Clear(bottom);
        _Paint(bottom, TOUCH_WIDTH, MAP_TITLE, orange);
        _Paint(bottom, TOUCH_WIDTH, CANYON, red);
        frame += wipe;
        Screens.Observe(top, bottom, frame++);
        Equal(LOADING, Screens.Current[^1].Destination);
        Array.Clear(bottom);
        _Paint(top, WIDTH, SUNLIGHT, orange);
        _Paint(top, WIDTH, ROCKS, red);
        frame += landing;
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Current.Any(layer => layer.Touch));
        frame += timeout;
        Screens.Observe(top, bottom, frame);
        Equal(true, Screens.Current[^1].Touch);
        Array.Clear(top);
        Screens.Observe(top, bottom, frame + wipe);
    }

    private static void _Touch(int x, int y, int expectedX, int expectedY)
    {
        Equal(true, Screens.Map(x, y, out var tx, out var ty));
        Equal((expectedX, expectedY), ((int)tx, (int)ty));
    }

    private static void _Paint(uint[] pixels, int width, Screens.Rect r, uint color) =>
        Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), row => Array.Fill(pixels, color, row * width + r.X, r.W));
}
