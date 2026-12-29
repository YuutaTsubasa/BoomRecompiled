using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalRaceTests
{
    private const int WIDTH = 400, TOUCH_WIDTH = 320, HEIGHT = 240;
    private const uint WHITE = 0xffffff, BLUE = 0x0055ff, BLACK = 0;
    private static readonly Screens.Rect TRACK = new(0, 0, 320, 180);
    private static readonly Screens.Rect FLAG = new(294, 64, 12, 48);
    private static readonly Screens.Rect RETRY = new(0, 168, 320, 72);
    private static readonly Screens.Rect ARROW = new(12, 14, 20, 16), TITLE = new(62, 14, 52, 12);
    private static readonly Screens.Rect EXIT = new(264, 190, 52, 46), STAT = new(64, 46, 162, 34);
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
        }
        finally
        {
            (Screens.Mode, Screens.FireAndIce, Screens.ViewWidth) = saved;
        }
    }

    private static void _Track(uint[] top, uint[] bottom, ref long frame)
    {
        const int upper = 66, middle = 88, lower = 110, left = 40, length = 240;
        const int ultrawide = 1680, center = 840, buttonX = 1602, buttonY = 651;
        const int statsX = 281, statsY = 209, panel = 1, halves = 2;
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
        Equal(center, position.X + position.W / halves);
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

    private static void _Touch(int x, int y, int expectedX, int expectedY)
    {
        Equal(true, Screens.Map(x, y, out var tx, out var ty));
        Equal((expectedX, expectedY), ((int)tx, (int)ty));
    }

    private static void _Paint(uint[] pixels, int width, Screens.Rect r, uint color) =>
        Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), row => Array.Fill(pixels, color, row * width + r.X, r.W));
}
