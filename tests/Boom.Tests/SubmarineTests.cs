using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class SubmarineTests
{
    private const int WIDTH = 400, HEIGHT = 240, TOUCH_WIDTH = 320;
    private const uint WHITE = 0xffffff, DARK = 0x103949;
    private static readonly Screens.Rect MAP = new(832, 198, 432, 324);

    private static readonly Screens.Rect TIMER = new(180, 4, 40, 2);
    private static readonly Screens.Rect CROWN = new(373, 7, 8, 6);
    private static readonly Screens.Rect LEFT = new(367, 16, 3, 14);
    private static readonly Screens.Rect RIGHT = new(385, 16, 3, 14);
    private static readonly Screens.Rect BASE = new(370, 30, 14, 3);

    private static readonly Screens.Rect RING = new(8, 8, 16, 12);
    private static readonly Screens.Rect GRID = new(64, 40, 192, 144);
    private static readonly Screens.Rect STAGE_MAP = new(936, 24, 320, 240);
    private const uint WATER = 0x0056cb;
    private static readonly Screens.Rect START = new(102, 212, 116, 10);
    private static readonly Screens.Rect FAINT_FINISH = new(150, 18, 20, 4);
    private static readonly Screens.Rect LEFT_RAIL = new(117, 126, 4, 22);
    private static readonly Screens.Rect RIGHT_RAIL = new(200, 126, 4, 22);
    private const uint GOLD = 0xffb000;
    private const int TRACK_WIDTH = 206;

    internal static void TouchMap()
    {
        const int start = 4000, afterLinger = 60;
        const int touchX = 1048, touchY = 360;
        const ushort middleX = 160, middleY = 120;
        const int promptRow = 192, promptWidth = 108;
        var top = new uint[WIDTH * HEIGHT];
        var bottom = new uint[TOUCH_WIDTH * HEIGHT];
        long frame = start;
        var mode = Screens.Mode;
        var fire = Screens.FireAndIce;
        try
        {
            Screens.Mode = ScreenMode.Single;
            Screens.FireAndIce = false;
            _Paint(top, TIMER);
            _Paint(top, CROWN);
            _Paint(top, LEFT);
            _Paint(top, RIGHT);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Current.Any(layer => layer.Touch));

            frame += afterLinger;
            _Paint(top, BASE);
            Array.Fill(bottom, WHITE, TOUCH_WIDTH * promptRow, promptWidth);
            Screens.Observe(top, bottom, frame++);
            Equal(MAP, Screens.Current.Single(layer => layer.Touch).Destination);
            Array.Fill(bottom, DARK);
            frame += afterLinger;
            Screens.Observe(top, bottom, frame++);
            Equal(MAP, Screens.Current.Single(layer => layer.Touch).Destination);
            Equal(true, Screens.Map(touchX, touchY, out var x, out var y));
            Equal((middleX, middleY), (x, y));

            _Paint(bottom, GRID, WATER);
            Screens.Observe(top, bottom, frame++);
            Equal(MAP, Screens.Current.Single(layer => layer.Touch).Destination);
            Equal(false, Screens.Widen);
            _Paint(top, RING, GOLD);
            Screens.Observe(top, bottom, frame++);
            Equal(STAGE_MAP, Screens.Current.Single(layer => layer.Touch).Destination);
            Equal(true, Screens.Widen);

            Array.Fill(bottom, DARK);
            _Paint(bottom, START);
            _Paint(bottom, FAINT_FINISH);
            _Paint(bottom, LEFT_RAIL);
            Screens.Observe(top, bottom, frame++);
            Equal(MAP, Screens.Current.Single(layer => layer.Touch).Destination);

            _Paint(bottom, RIGHT_RAIL);
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Widen);
            Equal(true, Screens.Current.Any(layer => layer.Touch && layer.Source.W == TRACK_WIDTH));
            _Paint(top, RING, DARK);
            frame += afterLinger;
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Widen);

            Array.Fill(bottom, DARK);
            Screens.Observe(top, bottom, frame++);
            Equal(MAP, Screens.Current.Single(layer => layer.Touch).Destination);

            Screens.FireAndIce = true;
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Current.Any(layer => layer.Touch));
            Screens.FireAndIce = false;
            Array.Clear(top);
            Screens.Observe(top, bottom, frame);
            Equal(false, Screens.Current.Any(layer => layer.Touch));
        }
        finally
        {
            Screens.Mode = mode;
            Screens.FireAndIce = fire;
        }
    }

    private static void _Paint(uint[] pixels, Screens.Rect rect, uint color = WHITE) =>
        Array.ForEach(Enumerable.Range(rect.Y, rect.H).ToArray(), row => Array.Fill(pixels, color, row * (pixels.Length / HEIGHT) + rect.X, rect.W));
}
