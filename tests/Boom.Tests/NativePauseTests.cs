using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class NativePauseTests
{
    private const int TOP_WIDTH = 400, WIDTH = 320, HEIGHT = 240, FIRST_FRAME = 3600;
    private const int CARD_X = 224, CARD_Y = 48, CARD_WIDTH = 832, CARD_HEIGHT = 624, NONE = -1;
    private const uint WHITE = 0xffffff, INK = 0x111111, GOLD = 0xffb000, CYAN = 0x00bbff, INDIGO = 0x2244d0;
    private const int HEADING_X = 126, HEADING_WIDTH = 68, HEADING_HEIGHT = 16, FIRE_TOP = 37, CRYSTAL_TOP = 14;
    private const int LABEL_X = 142, LABEL_WIDTH = 36, LABEL_HEIGHT = 8;
    private const int GLOW_X = 60, GLOW_WIDTH = 30, GLOW_HEIGHT = 20, RISE = 10;
    private const int OPTION_X = 110, OPTION_WIDTH = 100, PAUSE_ROW = 0;
    private static readonly Screens.Rect SELECT = new(12, 200, 28, 24), BACK = new(277, 200, 28, 24);
    private static readonly int[] FIRE_ROWS = [85, 124, 164, 203], CRYSTAL_ROWS = [70, 110, 148, 187];

    private static readonly ushort[] DISPLAY_Y = [65, 127, 158, 189], ORIGINAL_Y = [69, 108, 147, 186];

    internal static void TouchPage()
    {
        const int x = 640, y = 360, inside = 160, top = 120, layout = 65, leave = 204;
        Screens.Mode = ScreenMode.Single;
        Screens.Expand = false;
        Screens.Settings = new uint[WIDTH * HEIGHT];
        Equal(true, Screens.Map(x, y, out var tx, out var ty));
        Equal(inside, (int)tx);
        Equal(top, (int)ty);
        Equal(true, Ctr.PauseRows.Hit(false, inside, layout, out var row));
        Equal(MenuRow.Layout, (MenuRow)row);
        Equal(true, Ctr.PauseRows.Hit(true, inside, leave, out row));
        Equal(MenuRow.Leave, (MenuRow)row);
        Screens.Mode = ScreenMode.Windows;
        Equal(false, Screens.Map(x, y, out _, out _));
        Equal(true, Screens.Map(inside, top, out _, out _, lower: true));
        Screens.Settings = null;
        Screens.Mode = ScreenMode.Single;
    }

    internal static void TouchRows()
    {
        const int middle = 160, left = 24, right = 298;
        const ushort badge = 205;
        void CheckRow(bool fire, ushort input, ushort original)
        {
            Equal(false, Ctr.PauseRows.Touch(fire, middle, ref input, true));
            Equal(original, input);
        }

        void CheckTap(bool fire, ushort input)
        {
            Equal(true, Ctr.PauseRows.Touch(fire, middle, ref input, false));
            var y = badge;
            Equal(false, Ctr.PauseRows.Touch(fire, left, ref y, false));
            Equal(true, Ctr.PauseRows.Touch(fire, left, ref y, true));
            Equal(false, Ctr.PauseRows.Touch(fire, right, ref y, true));
            Equal(badge, y);
        }

        const ushort crystal = 96, fire = 111;
        CheckTap(false, crystal);
        CheckTap(true, fire);
        const int offset = 15;
        Array.ForEach(Enumerable.Range(PAUSE_ROW, DISPLAY_Y.Length).ToArray(), i =>
        {
            CheckRow(false, DISPLAY_Y[i], ORIGINAL_Y[i]);
            CheckRow(true, (ushort)(DISPLAY_Y[i] + offset), (ushort)(ORIGINAL_Y[i] + offset));
        });
    }

    internal static void HandheldNavigation()
    {
        const int options = 0, moves = 1, quit = 3;
        var nav = new PauseNavigation();
        PauseAction Move(int row, bool up = false, bool down = false) => nav.Route(row, true, up, down, false, false, false);
        Equal(PauseAction.Forward, Move(NONE, down: true));
        Equal(PauseAction.Forward, Move(options));
        Equal(PauseAction.Consume, Move(options, down: true));
        Equal(PauseAction.Consume, Move(options, down: true));
        Equal(PauseAction.Consume, Move(options));
        Equal(PauseAction.Settings, nav.Route(options, true, false, false, true, false, false));
        Equal(PauseAction.Forward, Move(options, down: true));
        Equal(PauseAction.Forward, Move(moves));
        Equal(PauseAction.Consume, Move(moves, up: true));
        Equal(PauseAction.Consume, Move(moves));
        Equal(PauseAction.Consume, Move(moves, down: true));
        Equal(false, nav.Focused);
        Equal(PauseAction.Forward, Move(moves));
        Equal(PauseAction.Settings, nav.Route(quit, true, false, false, false, false, true));
        Equal(PauseAction.Forward, nav.Route(quit, true, false, false, false, true, false));
        Equal(false, nav.Focused);
    }

    internal static void LyricNavigation()
    {
        var nav = new PauseNavigation();
        PauseAction Move(bool up = false, bool down = false, bool accept = false) =>
            nav.Route(PAUSE_ROW, false, up, down, accept, false, false);
        Equal(PauseAction.Forward, Move(accept: true));
        Equal(PauseAction.Consume, Move(down: true));
        Equal(PauseAction.Consume, Move());
        Equal(PauseAction.Settings, Move(accept: true));
        Equal(PauseAction.Consume, Move(up: true));
        Equal(PauseAction.Forward, Move());
        Equal(PauseAction.Consume, Move(down: true));
        Equal(PauseAction.Forward, nav.Route(NONE, false, false, false, true, false, true));
        Equal(false, nav.Focused);
    }

    internal static void NativePause()
    {
        var top = new uint[TOP_WIDTH * HEIGHT];
        var bottom = new uint[WIDTH * HEIGHT];
        long frame = FIRST_FRAME;
        void Paint(Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), y => Array.Fill(bottom, color, y * WIDTH + r.X, r.W));
        void Observe(int expected)
        {
            Screens.Observe(top, bottom, frame++);
            Equal(expected, Screens.PauseRow);
        }

        Screens.Mode = ScreenMode.Single;
        Array.ForEach(new[] { false, true }, fire =>
        {
            Screens.FireAndIce = fire;
            int[] centers = fire ? FIRE_ROWS : CRYSTAL_ROWS;
            int title = fire ? FIRE_TOP : CRYSTAL_TOP;
            Array.Fill(bottom, INK);
            Paint(new(HEADING_X, title, HEADING_WIDTH, HEADING_HEIGHT), GOLD);
            Paint(SELECT, WHITE);
            Paint(BACK, WHITE);
            Array.ForEach(centers, y => Paint(new(LABEL_X, y, LABEL_WIDTH, LABEL_HEIGHT), WHITE));
            Observe(NONE);
            Array.ForEach(centers, y =>
            {
                var glow = new Screens.Rect(GLOW_X, y - RISE, GLOW_WIDTH, GLOW_HEIGHT);
                Paint(glow, fire ? INDIGO : CYAN);
                Observe(Array.IndexOf(centers, y));
                Equal(new Screens.Rect(CARD_X, CARD_Y, CARD_WIDTH, CARD_HEIGHT), Screens.Current[^1].Destination);
                Paint(glow, INK);
            });

            Paint(new(GLOW_X, centers[PAUSE_ROW] - RISE, GLOW_WIDTH, GLOW_HEIGHT), fire ? INDIGO : CYAN);
            Paint(new(OPTION_X, title, OPTION_WIDTH, HEADING_HEIGHT), GOLD);
            Observe(NONE);
            Equal(true, Screens.Current[^1].Touch);
            Array.Clear(bottom);
            Observe(NONE);
        });
    }
}
