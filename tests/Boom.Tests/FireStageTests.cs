using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class FireStageTests
{
    private const int TOP_WIDTH = 400, WIDTH = 320, HEIGHT = 240, MARGIN = 24, WIDE_WIDTH = 1720;
    private const int START_FRAME = 520, TIMEOUT = 16, MAP_LAYERS = 2;
    private const int DRAG_X = 210, DRAG_Y = 126, RETURN_X = 27, RETURN_Y = 204;
    private const int HALVES = 2;
    private const int CENTER_X = ScreenLayout.CANVAS_WIDTH / HALVES, CENTER_Y = ScreenLayout.CANVAS_HEIGHT / HALVES;
    private static readonly Screens.Rect FRAME_LEFT = new(40, 76, 8, 60), FRAME_RIGHT = new(272, 76, 8, 60);
    private static readonly Screens.Rect FIRE_EDGE = new(306, 76, 8, 52), HEADING = new(120, 34, 62, 12);
    private static readonly Screens.Rect MESSAGE = new(98, 92, 126, 10), BRIGHT = new(8, 8, 40, 40);
    private const uint GOLD = 0xffb000, WHITE = 0xffffff, BLUE = 0x0055ff, BLACK = 0;
    private static readonly Screens.Rect TOUCH_SCREEN = new(0, 0, WIDTH, HEIGHT);
    private static readonly Screens.Rect RING = new(8, 8, 16, 12), TIMER = new(188, 4, 12, 8);
    private static readonly Screens.Rect PAN = new(12, 10, 34, 14);
    private static readonly Screens.Rect MAP = new(50, 216, 16, 16), ITEMS = new(254, 216, 16, 16);
    private static readonly Screens.Rect LEFT = new(10, 6, 18, 18), RIGHT = new(290, 6, 18, 18);

    internal static void MapAndTouch()
    {
        var saved = (Screens.Mode, Screens.FireAndIce, Screens.ViewWidth);
        var top = new uint[TOP_WIDTH * HEIGHT];
        var bottom = new uint[WIDTH * HEIGHT];
        var frame = START_FRAME;
        try
        {
            Screens.Mode = ScreenMode.Single;
            Screens.FireAndIce = true;
            Screens.Observe(top, bottom, frame++);
            _Paint(top, RING, GOLD);
            _Paint(top, TIMER, WHITE);
            _Paint(bottom, PAN, WHITE);
            _Paint(bottom, MAP, BLUE);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Widen);

            _Paint(bottom, ITEMS, BLUE);
            Screens.Observe(top, bottom, frame++);
            var page = Screens.Current;
            Equal(true, Screens.Widen);
            Equal(MAP_LAYERS, page.Length);
            Equal(Screens.Style.Card, page[^1].Style);
            Equal(TOUCH_SCREEN, page[^1].Source);
            _Paint(bottom, MAP, WHITE);
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Current == page);
            _CheckTouch(page, ScreenLayout.CANVAS_WIDTH);
            _CheckTouch(page, WIDE_WIDTH);
            Screens.Mode = ScreenMode.SideBySide;
            Equal(false, Screens.Current == page);

            Screens.Mode = ScreenMode.Single;
            Screens.ViewWidth = ScreenLayout.CANVAS_WIDTH;
            _Paint(bottom, BRIGHT, WHITE);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Current == page);

            Array.Clear(bottom);
            _Paint(bottom, HEADING, GOLD);
            _Paint(bottom, MESSAGE, WHITE);
            _Paint(bottom, FIRE_EDGE, GOLD);
            Screens.Observe(top, bottom, frame++);
            Equal(Screens.Style.FireHint, Screens.Current[^1].Style);
            _Paint(bottom, FRAME_LEFT, GOLD);
            Screens.Observe(top, bottom, frame++);
            Equal(Screens.Style.FireHint, Screens.Current[^1].Style);
            _Paint(bottom, FRAME_RIGHT, GOLD);
            Screens.Observe(top, bottom, frame++);
            Equal(TOUCH_SCREEN, Screens.Current[^1].Source);
            Equal(true, Screens.Map(CENTER_X, CENTER_Y, out var x, out var y));
            Equal(WIDTH / HALVES, (int)x);
            Equal(HEIGHT / HALVES, (int)y);
            _Paint(bottom, FRAME_RIGHT, BLACK);
            Screens.Observe(top, bottom, frame++);
            Equal(Screens.Style.FireHint, Screens.Current[^1].Style);

            Array.Clear(bottom);
            _Paint(bottom, LEFT, BLUE);
            _Paint(bottom, RIGHT, BLUE);
            Screens.Observe(top, bottom, frame++);
            Equal(true, Screens.Current.Length > MAP_LAYERS);
        }
        finally
        {
            Array.Clear(top);
            Array.Clear(bottom);
            Screens.Observe(top, bottom, frame + TIMEOUT);
            (Screens.Mode, Screens.FireAndIce, Screens.ViewWidth) = saved;
        }
    }

    private static void _CheckTouch(Screens.Layer[] page, int width)
    {
        Screens.ViewWidth = width;
        var bounds = Screens.Destination(page[^1], page);
        Equal(new Screens.Rect(width - WIDTH - MARGIN, ScreenLayout.CANVAS_HEIGHT - HEIGHT - MARGIN, WIDTH, HEIGHT), bounds);
        void Touch(int x, int y)
        {
            Equal(true, Screens.Map(bounds.X + x, bounds.Y + y, out var tx, out var ty));
            Equal(x, (int)tx);
            Equal(y, (int)ty);
        }

        Touch(DRAG_X, DRAG_Y);
        Touch(RETURN_X, RETURN_Y);
        Equal(false, Screens.Map(bounds.X + DRAG_X, MARGIN, out _, out _));
    }

    private static void _Paint(uint[] pixels, Screens.Rect area, uint color) =>
        Array.ForEach(Enumerable.Range(area.Y, area.H).ToArray(), y =>
            Array.Fill(pixels, color, y * (pixels.Length / HEIGHT) + area.X, area.W));
}
