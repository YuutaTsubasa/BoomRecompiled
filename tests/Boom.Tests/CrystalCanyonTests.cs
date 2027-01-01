using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalCanyonTests
{
    private const int TOP = 400, BOTTOM = 320, HEIGHT = 240, START = 15000, SETTLE = 130;
    private const uint GOLD = 0xffb000, RED = 0xef1900, BLUE = 0x2255ff, BEAM = 0xff55ff, WHITE = 0xffffff;
    private static readonly Screens.Rect SUN = new(100, 30, 120, 42), ROCKS = new(50, 110, 60, 20);
    private static readonly Screens.Rect LEFT = new(0, 14, 40, 16), RIGHT = new(280, 14, 40, 16), EXIT = new(260, 184, 60, 56);
    private static readonly Screens.Rect HEADING = new(100, 12, 100, 12), CLIFF = new(150, 80, 48, 48);
    private static readonly Screens.Rect LOADING = new(200, 30, 880, 660);
    private static readonly Screens.Rect TIMER = new(180, 0, 40, 2), RING = new(8, 8, 16, 12);
    private static readonly Screens.Rect SPARK = new(140, 130, 24, 24);

    internal static void CanyonTransitions()
    {
        var saved = (Screens.Mode, Screens.FireAndIce);
        var top = new uint[TOP * HEIGHT];
        var bottom = new uint[BOTTOM * HEIGHT];
        var frame = (long)START;
        void Observe() => Screens.Observe(top, bottom, frame++);
        try
        {
            Screens.Mode = ScreenMode.Single;
            Screens.FireAndIce = false;
            Observe();
            _Paint(top, SUN, GOLD);
            _Paint(top, ROCKS, RED);
            Observe();
            Equal(false, Screens.Current.Any(layer => layer.Touch));

            _Paint(bottom, LEFT, BEAM);
            _Paint(bottom, RIGHT, BEAM);
            _Paint(bottom, EXIT, BLUE);
            Observe();
            Equal(true, Screens.SlingshotActive);

            Array.Clear(top);
            Array.Clear(bottom);
            _Paint(bottom, HEADING, GOLD);
            _Paint(bottom, CLIFF, RED);
            Observe();
            Equal(LOADING, Screens.Current[^1].Destination);

            _Paint(top, TIMER, WHITE);
            _Paint(top, RING, GOLD);
            Array.Fill(bottom, BLUE);
            Observe();
            Equal(true, Screens.Widen);
            Array.Clear(top);
            Array.Clear(bottom);
            _Paint(bottom, SPARK, WHITE);
            frame += SETTLE;
            Observe();
            Equal(false, Screens.Current.Any(layer => layer.Touch));
        }
        finally
        {
            Array.Clear(top);
            Array.Clear(bottom);
            frame += SETTLE;
            Observe();
            (Screens.Mode, Screens.FireAndIce) = saved;
        }
    }

    private static void _Paint(uint[] pixels, Screens.Rect box, uint color) =>
        Array.ForEach(Enumerable.Range(box.Y, box.H).ToArray(), row =>
            Array.Fill(pixels, color, row * (pixels.Length / HEIGHT) + box.X, box.W));
}
