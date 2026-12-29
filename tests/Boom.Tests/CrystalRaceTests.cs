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
    private static readonly Screens.Rect PLAYER = new(90, 76, 9, 3), RIVAL = new(298, 98, 7, 3);
    private static readonly Screens.Rect RINGS = new(8, 8, 16, 12), CLOCK = new(188, 4, 12, 8);
    private static readonly Screens.Rect RESULTS = new(48, 384, 432, 324);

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
            Array.Clear(bottom);
            frame += timeout;
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Widen);
            _Results(top, bottom, ref frame);
            _RaceSummary(top, bottom, ref frame);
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
        const uint gold = 0xffcc00;
        Array.Clear(bottom);
        _Track(top, bottom, ref frame);
        _Paint(bottom, TOUCH_WIDTH, PLAYER, BLUE);
        _Paint(bottom, TOUCH_WIDTH, RIVAL, gold);
        _Paint(top, WIDTH, RINGS, gold);
        _Paint(top, WIDTH, CLOCK, WHITE);
        Screens.Observe(top, bottom, frame++);
        Equal(Screens.Style.Round, Screens.Current[player].Style);
        Equal(true, Screens.Current[player].Destination.X < Screens.Current[rival].Destination.X);
        Equal(gold, top[ring]);
        Equal(WHITE, top[timer]);
        Array.Clear(top);
        Array.Clear(bottom);
        _Paint(top, WIDTH, ARROW, WHITE);
        _Paint(top, WIDTH, TITLE, WHITE);
        _Paint(bottom, TOUCH_WIDTH, EXIT, BLUE);
        Screens.Observe(top, bottom, frame++);
        var display = Screens.DisplayBottom(bottom);
        Equal(gold, display[ringCopy]);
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

    private static void _Touch(int x, int y, int expectedX, int expectedY)
    {
        Equal(true, Screens.Map(x, y, out var tx, out var ty));
        Equal((expectedX, expectedY), ((int)tx, (int)ty));
    }

    private static void _Paint(uint[] pixels, int width, Screens.Rect r, uint color) =>
        Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), row => Array.Fill(pixels, color, row * width + r.X, r.W));
}
