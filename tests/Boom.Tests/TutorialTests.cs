using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class TutorialTests
{
    private const int TOP_WIDTH = 400, WIDTH = 320, HEIGHT = 240, START = 700, BUTTON_Y = 644, STRIP = 1;
    private const uint EMPTY = 0, WHITE = 0xffffff, GOLD = 0xffb000, BLUE = 0x0055ff, TAN = 0xe8ccaa;
    private static readonly Screens.Rect TIMER = new(180, 0, 40, 1), RING = new(5, 2, 35, 1);
    private static readonly Screens.Rect FRAME = new(306, 76, 8, 52), TEXT = new(100, 80, 80, 16);
    private static readonly Screens.Rect EXIT = new(260, 184, 60, 56), PAPER = new(106, 90, 206, 68);
    private static readonly Screens.Rect HEADING = new(126, 32, 60, 18), FIRE_HEADING = new(130, 32, 60, 18);
    private static readonly Screens.Rect HEADER_ART = new(270, 22, 24, 24), HIGHLIGHT = new(285, 24, 8, 8);
    private static readonly Screens.Rect FIRE_LINE = new(104, 124, 60, 10), FIRE_LAST = new(104, 155, 60, 10);
    private static readonly Screens.Rect GOGGLES = new(56, 49, 8, 8), TAIL = new(84, 114, 18, 43);
    private static readonly Screens.Rect FOREGROUND_ART = new(175, 177, 12, 8);
    private const int ULTRAWIDE = 1720;
    private const int BADGE_X = 685, PORTRAIT_X = 114, BADGE_LAYERS = 3, BADGE_INDEX = 2;

    internal static void ArtworkAndWrapping()
    {
        var top = new uint[TOP_WIDTH * HEIGHT];
        var bottom = new uint[WIDTH * HEIGHT];
        var saved = (Screens.FireAndIce, Screens.Mode, Screens.ViewWidth);
        var frame = (long)START;
        void Observe() => Screens.Observe(top, bottom, frame++);
        void Paint(Screens.Rect area, uint color) => _Fill(bottom, area, color);
        try
        {
            Screens.Mode = ScreenMode.Single;
            Screens.FireAndIce = false;
            _Fill(top, TIMER, WHITE);
            _Fill(top, RING, GOLD);
            Array.Fill(bottom, BLUE);
            Observe();
            Array.Clear(bottom);
            Paint(EXIT, BLUE);
            Paint(PAPER, TAN);
            Paint(HEADING, GOLD);
            Observe();
            var compact = Screens.Current[STRIP];
            Equal(Screens.Style.CrystalHint, compact.Style);
            Equal(false, Screens.ToggleHint(PORTRAIT_X, BUTTON_Y));
            Paint(HEADER_ART, BLUE);
            Paint(HIGHLIGHT, GOLD);
            Observe();
            Equal(BADGE_LAYERS, Screens.Current.Length);
            Equal(compact.Source, Screens.Current[STRIP].Source);
            Equal(Screens.Style.HintArt, Screens.Current[BADGE_INDEX].Style);
            Screens.ViewWidth = ULTRAWIDE;
            var badge = Screens.Current[BADGE_INDEX];
            var strip = Screens.Current[STRIP];
            Equal(badge.Destination, Screens.Destination(badge, Screens.Current));
            Equal(strip.Destination, Screens.Destination(strip, Screens.Current));
            Equal(false, Screens.Map(BADGE_X, BUTTON_Y, out _, out _));
            Equal(true, Screens.ToggleHint(BADGE_X, BUTTON_Y));
            Equal(Screens.Style.HintArt, Screens.Current[BADGE_INDEX].Style);
            Equal(true, Screens.ToggleHint(BADGE_X, BUTTON_Y));
            Paint(HEADER_ART, TAN);
            Observe();
            Equal(compact, Screens.Current[STRIP]);

            Screens.FireAndIce = true;
            Array.Fill(bottom, BLUE);
            Observe();
            Array.Clear(bottom);
            Paint(FRAME, GOLD);
            Paint(TEXT, WHITE);
            Paint(FIRE_HEADING, GOLD);
            Observe();
            var brief = Screens.Current[STRIP];
            Equal(Screens.Style.FireHint, brief.Style);
            Paint(GOGGLES, GOLD);
            Paint(TAIL, WHITE);
            Observe();
            Equal(brief, Screens.Current[STRIP]);
            Paint(GOGGLES, EMPTY);
            Paint(TAIL, EMPTY);
            Paint(FIRE_LINE, WHITE);
            Observe();
            var medium = Screens.Current[STRIP].Destination;
            Equal(true, medium.H > brief.Destination.H);
            Paint(FOREGROUND_ART, WHITE);
            Observe();
            Equal(medium, Screens.Current[STRIP].Destination);
            Paint(FOREGROUND_ART, EMPTY);
            Paint(FIRE_LAST, WHITE);
            Observe();
            Equal(true, Screens.Current[STRIP].Destination.H > medium.H);
            Equal(brief.Destination.W, Screens.Current[STRIP].Destination.W);
        }
        finally
        {
            Array.Clear(top);
            Array.Clear(bottom);
            Observe();
            (Screens.FireAndIce, Screens.Mode, Screens.ViewWidth) = saved;
        }
    }

    private static void _Fill(uint[] pixels, Screens.Rect area, uint color) =>
        Array.ForEach(Enumerable.Range(area.Y, area.H).ToArray(), y =>
            Array.Fill(pixels, color, y * (pixels.Length / HEIGHT) + area.X, area.W));
}
