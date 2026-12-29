using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalStageTests
{
    private static readonly Screens.Rect EXIT = new(260, 184, 60, 56), PAPER = new(106, 90, 206, 68);
    private static readonly Screens.Rect HEADING = new(126, 32, 60, 18);
    private static readonly Screens.Rect LEFT = new(0, 14, 40, 16), RIGHT = new(280, 14, 40, 16);

    internal static void ResumePrompts()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240, start = 800, pause = 60, banner = 1;
        const int clock = 180, clockWidth = 40, rings = 805, ringWidth = 35, buttonX = 610, buttonY = 644;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff, tan = 0xe8ccaa, magenta = 0xff55ff;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        void Paint(Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), row => Array.Fill(bottom, color, row * bottomWidth + r.X, r.W));

        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        long frame = start;
        void Resume()
        {
            frame += pause;
            Screens.Observe(new uint[top.Length], new uint[bottom.Length], frame++);
            Equal(false, Screens.Widen);
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Widen);
        }

        Array.Fill(top, white, clock, clockWidth);
        Array.Fill(top, gold, rings, ringWidth);
        Array.Fill(bottom, blue);
        Screens.Observe(top, bottom, frame++);
        Array.Clear(bottom);
        Paint(EXIT, blue);
        Paint(PAPER, tan);
        Paint(HEADING, gold);
        Resume();
        Equal(Screens.Style.CrystalHint, Screens.Current[banner].Style);
        Equal(true, Screens.ToggleHint(buttonX, buttonY));
        Equal(true, Screens.ToggleHint(buttonX, buttonY));

        Array.Clear(bottom);
        Paint(EXIT, blue);
        Paint(LEFT, magenta);
        Paint(RIGHT, magenta);
        Resume();
        Equal(true, Screens.SlingshotActive);
        Array.Clear(top);
        Array.Clear(bottom);
        Screens.Observe(top, bottom, frame + pause);
        Equal(false, Screens.SlingshotActive);
    }

    internal static void RingFlash()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240, start = 1000, gap = 20, topOnly = 1;
        const int clock = 180, clockWidth = 40, ring = 805, diameter = 35;
        const int edgeX = 41, edgeY = 12, edgeWidth = 7, edgeHeight = 12;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        long frame = start;
        Screens.Observe(top, bottom, frame++);
        Array.Fill(top, white, clock, clockWidth);
        Array.Fill(bottom, blue);
        Array.ForEach(Enumerable.Range(edgeY, edgeHeight).ToArray(), y =>
            Array.Fill(top, gold, y * topWidth + edgeX, edgeWidth));
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Widen);

        Array.Fill(top, gold, ring, diameter);
        Screens.Observe(top, bottom, frame);
        Equal(true, Screens.Widen);
        Array.Fill(top, white, ring, diameter);
        frame += gap;
        Screens.Observe(top, bottom, frame);
        Equal(true, Screens.Widen);
        Array.Clear(bottom);
        frame += gap;
        Screens.Observe(top, bottom, frame);
        Equal(true, Screens.Widen);
        Equal(topOnly, Screens.Current.Length);
        Array.Clear(top, clock, clockWidth);
        frame += gap;
        Screens.Observe(top, bottom, frame);
        Equal(false, Screens.Widen);
    }
}
