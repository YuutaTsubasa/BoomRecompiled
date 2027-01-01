using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalHudTests
{
    private static readonly Screens.Rect FINISH = new(136, 16, 48, 12);
    private static readonly Screens.Rect START = new(102, 212, 116, 10);
    private static readonly Screens.Rect RIGHT = new(248, 188, 60, 48);
    private static readonly Screens.Rect MARKER = new(36, 178, 60, 60);
    private static readonly Screens.Rect MOVED = new(36, 62, 60, 60);
    private static readonly Screens.Rect RING_COUNTER = new(8, 10, 118, 12);

    private static readonly Screens.Rect GRID = new(64, 40, 192, 144);
    private static readonly Screens.Rect HEADER = new(0, 0, 320, 40);
    private static readonly Screens.Rect ROW = new(4, 52, 308, 36);
    private static readonly Screens.Rect BACK = new(186, 180, 60, 60), LEFT = new(0, 180, 60, 60);

    private const int WIPE_START = 16, WIPE_END = 94, AFTER_RETRY = 140;

    internal static void Tunnel()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240;
        const int clock = 180, clockWidth = 40, rings = 805, ringWidth = 35, start = 540;
        const int layerCount = 3, track = 1, trackX = 63, trackY = 51;
        const int buttonX = 1200, buttonY = 650, buttonMin = 242, buttonTop = 179;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff, black = 0;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        void Paint(Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), row => Array.Fill(bottom, color, row * bottomWidth + r.X, r.W));
        void PaintCounter(uint color) =>
            Array.ForEach(Enumerable.Range(RING_COUNTER.Y, RING_COUNTER.H).ToArray(),
                row => Array.Fill(top, color, row * topWidth + RING_COUNTER.X, RING_COUNTER.W));

        Array.Fill(top, white, clock, clockWidth);
        Array.Fill(top, gold, rings, ringWidth);
        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        long frame = start;
        Paint(RIGHT, blue);
        Paint(MARKER, blue);
        Paint(FINISH, white);
        Screens.Observe(top, bottom, frame++);
        var normal = Screens.Current;
        Paint(START, white);
        Screens.Observe(top, bottom, frame++);
        var tunnel = Screens.Current;
        Equal(true, Screens.Widen);
        Equal(layerCount, tunnel.Length);
        Equal(false, normal == tunnel);
        Equal(height, tunnel[track].Source.H);
        Equal(true, tunnel[track].Source.X <= MARKER.X);
        Equal(true, tunnel[track].Source.X + tunnel[track].Source.W >= START.X + START.W);
        Paint(MARKER, black);
        Paint(MOVED, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(tunnel, Screens.Current);
        Equal(true, Screens.Map(buttonX, buttonY, out var x, out var y));
        Equal(true, x >= buttonMin && y >= buttonTop);
        Equal(true, Screens.Map(tunnel[track].Destination.X + trackX, tunnel[track].Destination.Y + trackY, out x, out y));
        Equal(tunnel[track].Source.X + trackX, (int)x);
        Equal(trackY, (int)y);
        PaintCounter(white);
        Screens.Observe(top, bottom, frame++);
        Equal(tunnel, Screens.Current);
        Equal(true, Screens.HighResolution);
        Paint(FINISH, black);
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.HighResolution);
        PaintCounter(black);
        Paint(FINISH, white);
        Screens.Observe(top, bottom, frame++);
        Equal(tunnel, Screens.Current);
        Array.Clear(bottom);
        Array.Clear(top);
        Paint(FINISH, white);
        frame += WIPE_START;
        Screens.Observe(top, bottom, frame++);
        Equal(tunnel, Screens.Current);
        Array.Fill(top, white, clock, clockWidth);
        Array.Fill(top, gold, rings, ringWidth);
        Paint(START, white);
        Paint(FINISH, white);
        Paint(RIGHT, blue);
        Paint(MOVED, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(tunnel, Screens.Current);
        _CheckPages(bottom, top, ref frame);
        Array.Clear(bottom);
        Paint(START, white);
        Paint(FINISH, white);
        Screens.FireAndIce = true;
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Current == tunnel);
        Screens.FireAndIce = false;
        Screens.Observe(top, bottom, frame++);
        Equal(tunnel, Screens.Current);
        Array.Clear(top);
        Array.Clear(bottom);
        Screens.Observe(top, bottom, frame + WIPE_END);
        Equal(true, Screens.HighResolution);
        Screens.Observe(top, bottom, frame + AFTER_RETRY);
        Equal(false, Screens.Widen);
    }

    private static void _CheckPages(uint[] bottom, uint[] top, ref long frame)
    {
        const int width = 320, height = 240, pageSize = 2;
        const uint grid = 0x0059ca, land = 0xcee3fe, wood = 0xa34a16, blue = 0x0055ff;
        void Paint(Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), y => Array.Fill(bottom, color, y * width + r.X, r.W));

        Array.Clear(bottom);
        Paint(GRID, grid);
        Paint(MARKER, blue);
        Paint(RIGHT, blue);
        Screens.Observe(top, bottom, frame++);
        var page = Screens.Current;
        Equal(pageSize, page.Length);
        Equal(width, page[^1].Source.W);
        Equal(height, page[^1].Source.H);
        _CheckCorner(page);
        Paint(FINISH, land);
        Paint(START, land);
        Screens.Observe(top, bottom, frame++);
        Equal(page, Screens.Current);
        _CheckCorner(Screens.Current);
        Paint(GRID, land);
        Screens.Observe(top, bottom, frame++);
        Equal(page, Screens.Current);
        Array.Clear(bottom);
        Paint(HEADER, wood);
        Paint(ROW, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(page, Screens.Current);
        _CheckCorner(Screens.Current);
        Array.Clear(bottom);
        Paint(GRID, land);
        Paint(LEFT, blue);
        Paint(BACK, blue);
        Paint(RIGHT, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(page, Screens.Current);
        _CheckCorner(Screens.Current);
        const int wipe = 16;
        const uint black = 0, gold = 0xffb000;
        const int rings = 805, ringWidth = 35;
        Array.Fill(top, black, rings, ringWidth);
        frame += wipe;
        Screens.Observe(top, bottom, frame++);
        Equal(page, Screens.Current);
        Array.Fill(top, gold, rings, ringWidth);
        Array.Clear(bottom);
        Paint(MARKER, blue);
        Paint(RIGHT, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(false, page == Screens.Current);
    }

    private static void _CheckCorner(Screens.Layer[] page)
    {
        const int margin = 24, wide = 1720, rightX = 272, rightY = 206, oldX = 296, oldY = 662;
        int previous = Screens.ViewWidth;
        try
        {
            void CheckWidth(int width)
            {
                Screens.ViewWidth = width;
                var bounds = Screens.Destination(page[^1], page);
                Equal(margin, bounds.Y);
                Equal(margin, width - bounds.X - bounds.W);
                Equal(true, Screens.Map(bounds.X + rightX, bounds.Y + rightY, out var x, out var y));
                Equal(rightX, (int)x);
                Equal(rightY, (int)y);
                Equal(false, Screens.Map(oldX, oldY, out _, out _));
            }

            CheckWidth(ScreenLayout.CANVAS_WIDTH);
            CheckWidth(wide);
        }
        finally { Screens.ViewWidth = previous; }
    }
}
