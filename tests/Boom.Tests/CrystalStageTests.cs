using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalStageTests
{
    private static readonly Screens.Rect EXIT = new(260, 184, 60, 56), PAPER = new(106, 90, 206, 68);
    private static readonly Screens.Rect HEADING = new(126, 32, 60, 18);
    private static readonly Screens.Rect LEFT = new(0, 14, 40, 16), RIGHT = new(280, 14, 40, 16);
    private static readonly Screens.Rect LAUNCHER = new(0, 34, 60, 68);
    private const uint LAUNCHER_BLUE = 0x15203b;

    private static readonly Screens.Rect TIMER = new(180, 0, 40, 2), RING = new(8, 8, 16, 12);
    private static readonly Screens.Rect[] TREE = [new(373, 7, 8, 6), new(367, 16, 3, 14), new(385, 16, 3, 14), new(370, 30, 14, 3)];
    private static readonly Screens.Rect GLOW = new(185, 105, 20, 12), SKY = new(0, 10, 400, 24);
    private static readonly Screens.Rect BADGE = new(34, 83, 252, 50), GEM = new(120, 96, 20, 20);
    private static readonly Screens.Rect MAP_BUTTON = new(0, 180, 20, 20), ITEMS_BUTTON = new(260, 180, 40, 40);
    private static readonly Screens.Rect SELECT_BUTTON = new(0, 180, 48, 60), BACK_BUTTON = new(272, 180, 48, 60);
    private static readonly Screens.Rect SELECT_TEXT = new(50, 215, 64, 20), BACK_TEXT = new(210, 215, 52, 20);
    private static readonly Screens.Rect PAUSE_RAYS = new(180, 90, 40, 56);

    internal static void StageLookalikes()
    {
        const int width = 400, lower = 320, height = 240, start = 1200;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff, copper = 0xaa5500, cyan = 0x00ffff;
        var top = new uint[width * height];
        var bottom = new uint[lower * height];
        void Paint(uint[] pixels, Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), y =>
                Array.Fill(pixels, color, y * (pixels.Length / height) + r.X, r.W));

        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        long frame = start;
        Screens.Observe(top, bottom, frame++);
        Paint(top, TIMER, white);
        Paint(top, RING, gold);
        Paint(bottom, MAP_BUTTON, blue);
        Paint(bottom, ITEMS_BUTTON, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Array.ForEach(TREE, r => Paint(top, r, white));
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Array.Clear(top);
        Paint(top, TIMER, white);
        Paint(top, RING, gold);
        Paint(bottom, BADGE, copper);
        Paint(bottom, GEM, cyan);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Paint(top, SKY, blue);
        Paint(top, RING, gold);
        Paint(top, GLOW, white);
        Array.Clear(bottom);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Paint(top, RING, blue);
        Screens.Observe(top, bottom, frame);
        Equal(false, Screens.Widen);
        Equal(true, Screens.Current.Any(layer => layer.Touch));
    }

    internal static void PauseTransition()
    {
        const int width = 400, lower = 320, height = 240, start = 1400, hold = 3600;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff, brass = 0xaa5500, cyan = 0x00ffff, tan = 0xe8ccaa;
        var top = new uint[width * height];
        var bottom = new uint[lower * height];
        void Paint(uint[] pixels, Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), y =>
                Array.Fill(pixels, color, y * (pixels.Length / height) + r.X, r.W));
        void Stage()
        {
            Array.Clear(top);
            Paint(top, TIMER, white);
            Paint(top, RING, gold);
        }

        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        long frame = start;
        Screens.Observe(top, bottom, frame++);
        Stage();
        Paint(bottom, EXIT, blue);
        Paint(bottom, PAPER, tan);
        Paint(bottom, HEADING, gold);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);

        Array.Clear(bottom);
        Paint(bottom, SELECT_BUTTON, blue);
        Paint(bottom, BACK_BUTTON, blue);
        Paint(bottom, SELECT_TEXT, white);
        Paint(bottom, BACK_TEXT, white);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Array.Clear(top);
        Screens.Observe(top, bottom, frame++);
        Equal(Screens.Style.PauseArt, Screens.Current.First().Style);
        Screens.Observe(top, bottom, frame++);
        Equal(Screens.Style.PauseArt, Screens.Current.First().Style);
        Paint(top, PAUSE_RAYS, white);
        Screens.Observe(top, bottom, frame++);
        Equal(Screens.Style.PauseArt, Screens.Current.First().Style);
        Equal(Screens.Style.PauseMenu, Screens.Current.Last().Style);

        frame += hold;
        Stage();
        Array.Clear(bottom);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Paint(bottom, BADGE, brass);
        Paint(bottom, GEM, cyan);
        Paint(bottom, EXIT, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Array.Clear(top);
        Screens.Observe(top, bottom, frame);
        Equal(false, Screens.Widen);
        Equal(true, Screens.HighResolution);
    }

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
        frame += pause;
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.SlingshotActive);

        Paint(LEFT, magenta);
        Paint(RIGHT, magenta);
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.SlingshotActive);
        Paint(EXIT, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.SlingshotActive);
        Equal(true, Screens.HighResolution);
        Array.Clear(bottom);
        Paint(LAUNCHER, LAUNCHER_BLUE);
        Paint(EXIT, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.SlingshotActive);
        Array.Clear(bottom);
        Paint(LAUNCHER, LAUNCHER_BLUE);
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.SlingshotActive);
        Equal(true, Screens.Widen);
        Equal(false, Screens.Current.Any(layer => layer.Touch));
        Array.Fill(top, blue);
        Array.ForEach(Enumerable.Range(GLOW.Y, GLOW.H).ToArray(), row => Array.Fill(top, white, row * topWidth + GLOW.X, GLOW.W));
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.HighResolution);
        Array.Clear(top);
        Array.Clear(bottom);
        Screens.Observe(top, bottom, frame);
        Equal(false, Screens.SlingshotActive);
        Equal(false, Screens.Widen);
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
