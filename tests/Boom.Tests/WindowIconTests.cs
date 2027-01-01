using Boom.Launcher;
using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class WindowIconTests
{
    private const int WIDTH = 320, HEIGHT = 240;
    private const int CENTER = WindowIcon.SIDE * (WindowIcon.SIDE / 2) + WindowIcon.SIDE / 2;
    private const uint BLUE = 0xff0055ff, GRAY = 0xff888888, RED = 0xffee2255, GOLD = 0xffffb000;
    private static readonly Screens.Rect FIRST = new(0, 0, 80, 164), SECOND = new(80, 0, 80, 164);
    private static readonly Screens.Rect FIRE = new(96, 12, 128, 128);

    internal static void DefaultIcon()
    {
        const int corner = 0, middle = 32, left = 21, upper = 14, lower = 49;
        const uint clear = 0, highlight = 0xfdfbf1ba, orange = 0xfdfa5701;
        var pixels = WindowIcon.LAUNCHER.Pixels;
        Equal(clear, pixels[corner]);
        Equal(highlight, pixels[upper * WindowIcon.SIDE + middle]);
        Equal(orange, pixels[lower * WindowIcon.SIDE + left]);
    }

    internal static void Portraits()
    {
        var tracker = new Screens.PortraitTracker();
        var bottom = new uint[WIDTH * HEIGHT];
        void Paint(Screens.Rect area, uint color) =>
            Array.ForEach(Enumerable.Range(area.Y, area.H).ToArray(), y => Array.Fill(bottom, color, y * WIDTH + area.X, area.W));

        void Observe(bool fire)
        {
            tracker.Sample(bottom, fire, true);
            tracker.Sample(bottom, fire, true);
        }

        Paint(FIRST, BLUE);
        Paint(SECOND, GRAY);
        Observe(false);
        var initial = tracker.Icon;
        Equal(BLUE, initial.Pixels[CENTER]);
        Observe(false);
        Equal(true, tracker.Icon == initial);
        Paint(FIRST, GRAY);
        Paint(SECOND, RED);
        Observe(false);
        Equal(RED, tracker.Icon.Pixels[CENTER]);
        Equal(BLUE, initial.Pixels[CENTER]);

        Array.Clear(bottom);
        Observe(false);
        Equal(true, tracker.Icon == WindowIcon.LAUNCHER);
        Paint(FIRE, RED);
        Observe(true);
        Equal(RED, tracker.Icon.Pixels[CENTER]);
        Paint(FIRE, BLUE);
        tracker.Sample(bottom, true, true);
        Paint(FIRE, GOLD);
        tracker.Sample(bottom, true, true);
        Equal(RED, tracker.Icon.Pixels[CENTER]);
        tracker.Sample(bottom, true, true);
        Equal(GOLD, tracker.Icon.Pixels[CENTER]);
        tracker.Sample(bottom, true, false);
        Equal(true, tracker.Icon == WindowIcon.LAUNCHER);
    }
}
