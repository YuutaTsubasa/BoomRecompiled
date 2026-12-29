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

    private static void _Paint(uint[] top, Screens.Rect rect) =>
        Array.ForEach(Enumerable.Range(rect.Y, rect.H).ToArray(), row => Array.Fill(top, WHITE, row * WIDTH + rect.X, rect.W));
}
