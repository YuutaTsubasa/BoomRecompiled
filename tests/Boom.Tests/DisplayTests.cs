using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class DisplayTests
{
    private static readonly Screens.Rect FRAME = new(306, 76, 8, 52), TEXT = new(100, 80, 80, 16);
    private static readonly Screens.Rect EXIT = new(260, 184, 60, 56), PAPER = new(106, 90, 206, 68);
    private static readonly Screens.Rect HEADING = new(126, 32, 60, 18);

    internal static void LayoutSelection()
    {
        const int previous = -1;
        const string side = "sidebyside", unknown = "invalid", outOfRange = "42";
        Equal(ScreenMode.Single, ScreenLayout.Parse(null));
        Equal(ScreenMode.SideBySide, ScreenLayout.Parse(side));
        Equal(ScreenMode.Inset, ScreenLayout.Parse(unknown, ScreenMode.Inset));
        Equal(ScreenMode.Single, ScreenLayout.Parse(outOfRange));
        Equal(ScreenMode.Inset, ScreenMode.Single.Next());
        Equal(ScreenMode.SideBySide, ScreenMode.Inset.Next());
        Equal(ScreenMode.Single, ScreenMode.SideBySide.Next());
        Equal(ScreenMode.SideBySide, ScreenMode.Single.Next(previous));
    }

    internal static void Letterboxing()
    {
        const int fullWidth = 1920, fullHeight = 1080, square = 720, wide = 2560;
        const float origin = 0, enlarged = 1.5f, reduced = 0.5625f, vertical = 157.5f, horizontal = 320;
        Equal((origin, origin, enlarged), ScreenLayout.Fit(fullWidth, fullHeight));
        Equal((origin, vertical, reduced), ScreenLayout.Fit(square, square));
        Equal((horizontal, origin, enlarged), ScreenLayout.Fit(wide, fullHeight));
    }

    internal static void StageHints()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff, tan = 0xe8ccaa;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        const int clock = 180, clockWidth = 40, rings = 805, ringWidth = 35, start = 100;
        const int buttonX = 610, buttonY = 644, outside = 500, exitX = 604, exitY = 528, touchX = 300, touchY = 210;
        const int strip = 1;
        void Paint(Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), row => Array.Fill(bottom, color, row * bottomWidth + r.X, r.W));

        Array.Fill(top, white, clock, clockWidth);
        Array.Fill(top, gold, rings, ringWidth);
        Screens.Mode = ScreenMode.Single;
        long frame = start;
        Array.ForEach(new[] { false, true }, fire =>
        {
            Screens.FireAndIce = fire;
            Array.Fill(bottom, blue);
            Screens.Observe(top, bottom, frame++);
            Array.Clear(bottom);
            if (fire)
            {
                Paint(FRAME, gold);
                Paint(TEXT, white);
            }
            else
            {
                Paint(EXIT, blue);
                Paint(PAPER, tan);
            }

            Paint(HEADING, gold);
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Widen);
            Equal(fire ? Screens.Style.FireHint : Screens.Style.CrystalHint, Screens.Current[strip].Style);
            Equal(false, Screens.Map(buttonX, buttonY, out _, out _));
            Equal(false, Screens.ToggleHint(buttonX, outside));
            Equal(true, Screens.ToggleHint(buttonX, buttonY));
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Map(exitX, exitY, out var x, out var y));
            Equal((touchX, touchY), ((int)x, (int)y));
            Equal(true, Screens.ToggleHint(buttonX, buttonY));
            Equal(false, Screens.Map(exitX, exitY, out _, out _));
            Screens.Expand = true;
            Equal(false, Screens.ToggleHint(buttonX, buttonY));
            Screens.Expand = false;
            Equal(true, Screens.ToggleHint(buttonX, buttonY));
            Array.Clear(bottom);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.ToggleHint(buttonX, buttonY));
        });
    }
}
