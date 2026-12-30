using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class DisplayTests
{
    private static readonly Screens.Rect FRAME = new(306, 76, 8, 52), TEXT = new(100, 80, 80, 16);
    private static readonly Screens.Rect EXIT = new(260, 184, 60, 56), PAPER = new(106, 90, 206, 68);
    private static readonly Screens.Rect HEADING = new(126, 32, 60, 18);

    private static readonly Screens.Rect COVER_GOLD = new(100, 30, 160, 58);
    private static readonly Screens.Rect COVER_RED = new(50, 108, 112, 36);
    private static readonly Screens.Rect PREVIOUS_ARROW = new(50, 80, 70, 70);
    private static readonly Screens.Rect NEXT_ARROW = new(196, 80, 70, 70);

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
        Equal(ScreenMode.Windows, ScreenMode.SideBySide.Next());
        Equal(ScreenMode.DualFullscreen, ScreenMode.Windows.Next());
        Equal(ScreenMode.Single, ScreenMode.DualFullscreen.Next());
        Equal(ScreenMode.DualFullscreen, ScreenMode.Single.Next(previous));
        Equal(ScreenMode.Windows, ScreenLayout.Parse(ScreenMode.Windows.ToString()));
        Equal(ScreenMode.DualFullscreen, ScreenLayout.Parse(ScreenMode.DualFullscreen.ToString()));
    }

    internal static void SeparateScreens()
    {
        const int upperWidth = 1920, lowerWidth = 1240, height = 1080, lowerHeight = 930;
        const float origin = 0, left = 60, upperScale = 4.5f, top = 75, lowerScale = 3.875f;
        const int centerX = 620, centerY = 540, beforeTop = 74;
        const ushort touchX = 160, touchY = 120;
        var mode = Screens.Mode;
        Screens.Mode = ScreenMode.Windows;
        Equal(Screens.UPPER, Screens.Current);
        Equal((left, origin, upperScale), Screens.Fit(upperWidth, height, Screens.Current));
        Equal(false, Screens.Map(touchX, touchY, out _, out _));
        Screens.Mode = ScreenMode.DualFullscreen;
        Equal(Screens.UPPER, Screens.Current);
        var fit = Screens.Fit(lowerWidth, height, Screens.LOWER);
        Equal((origin, top, lowerScale), fit);
        Equal(true, Screens.Map(centerX / fit.Scale, (centerY - fit.Y) / fit.Scale, out var x, out var y, lower: true));
        Equal((touchX, touchY), (x, y));
        Equal(false, Screens.Map(origin, (beforeTop - fit.Y) / fit.Scale, out _, out _, lower: true));
        Equal(false, Screens.Map(origin, lowerHeight / fit.Scale, out _, out _, lower: true));
        Screens.Expand = true;
        Equal(true, Screens.Map(centerX, centerY, out _, out _));
        Screens.Expand = false;
        Screens.Mode = mode;
    }

    internal static void MonitorAssignments()
    {
        const int none = 0, first = 1, second = 2, third = 3, previous = -1, next = 1;
        DisplayPair automatic = default;
        var normal = new DisplayPair(first, second);
        var reversed = new DisplayPair(second, first);
        var thirdScreen = new DisplayPair(second, third);
        Equal(automatic, normal.Resolve(first, first));
        Equal(normal, automatic.Resolve(second, first));
        Equal(reversed, automatic.Resolve(second, second));
        Equal(reversed, new DisplayPair(none, first).Resolve(second, first));
        Equal(reversed, new DisplayPair(second, none).Resolve(second, first));
        Equal(reversed, thirdScreen.Resolve(second, first));
        Equal(thirdScreen, thirdScreen.Resolve(third, first));
        Equal(thirdScreen, automatic.Resolve(third, second, third));
        Equal(reversed, normal.Adjust(false, next, second));
        Equal(reversed, normal.Adjust(true, previous, second));
        Equal(reversed, automatic.Swap(second, first));
        Equal(normal, reversed.Swap(second, first));
        Equal(new DisplayPair(none, second), normal.Adjust(false, previous, second));
    }

    internal static void Letterboxing()
    {
        const int fullWidth = 1920, fullHeight = 1080, square = 720, wide = 2560;
        const float origin = 0, enlarged = 1.5f, reduced = 0.5625f, vertical = 157.5f, horizontal = 320;
        Equal((origin, origin, enlarged), ScreenLayout.Fit(fullWidth, fullHeight));
        Equal((origin, vertical, reduced), ScreenLayout.Fit(square, square));
        Equal((horizontal, origin, enlarged), ScreenLayout.Fit(wide, fullHeight));
    }

    internal static void CrystalShopTransition()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240, start = 600;
        long frame = start;
        const int headingStart = 12, textWidth = 100, row = 16, plankHeight = 12;
        const uint gold = 0xffb000, wood = 0xa34a16;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        Array.Fill(bottom, gold, row * bottomWidth + headingStart, textWidth);
        Screens.Observe(top, bottom, frame++);
        var loading = Screens.Current;
        Equal(true, loading[^1].Touch);

        Array.ForEach(Enumerable.Range(row + 1, plankHeight).ToArray(), y =>
            Array.Fill(bottom, wood, y * bottomWidth + headingStart, textWidth));
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Current[^1].Touch);
        Array.Clear(bottom);
        Screens.Observe(top, bottom, frame++);
        Equal(false, Screens.Current[^1].Touch);
        Array.Fill(bottom, gold, row * bottomWidth + headingStart, textWidth);
        Screens.Observe(top, bottom, frame++);
        Equal(loading, Screens.Current);
    }

    internal static void CrystalComic()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240, start = 650;
        const int pageLayer = 2, origin = 0, signHeight = 40, nextX = 1120, nextY = 520;
        const uint gold = 0xffb000, red = 0xe03510, wood = 0xa34a16, blue = 0x0055ff;
        long frame = start;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        void Paint(uint[] pixels, int width, Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), y => Array.Fill(pixels, color, y * width + r.X, r.W));

        Paint(top, topWidth, COVER_GOLD, gold);
        Paint(top, topWidth, COVER_RED, red);
        Screens.Observe(top, bottom, frame++);
        var title = Screens.Current;
        Equal(true, title[^1].Touch);
        Array.Fill(bottom, wood, origin, bottomWidth * signHeight);
        Paint(bottom, bottomWidth, PREVIOUS_ARROW, blue);
        Screens.Observe(top, bottom, frame++);
        Equal(title, Screens.Current);
        Paint(bottom, bottomWidth, NEXT_ARROW, blue);
        Screens.Observe(top, bottom, frame++);
        var comic = Screens.Current;
        Equal(false, comic[^pageLayer].Touch);
        Equal(Screens.Style.Plain, comic[^pageLayer].Style);
        Equal(true, comic[^1].Touch);
        Equal(true, Screens.Map(nextX, nextY, out _, out _));
        Array.Clear(top);
        Screens.Observe(top, bottom, frame++);
        Equal(comic, Screens.Current);
        Paint(top, topWidth, COVER_GOLD, gold);
        Paint(top, topWidth, COVER_RED, red);
        Screens.Observe(top, bottom, frame++);
        Equal(comic, Screens.Current);
        Screens.FireAndIce = true;
        Screens.Observe(top, bottom, frame);
        Equal(title, Screens.Current);
        Screens.FireAndIce = false;
    }

    internal static void StageHints()
    {
        const int topWidth = 400, bottomWidth = 320, height = 240;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff, tan = 0xe8ccaa;
        var top = new uint[topWidth * height];
        var bottom = new uint[bottomWidth * height];
        const int clock = 180, clockWidth = 40, rings = 805, ringWidth = 35, start = 700;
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
            if (!fire)
            {
                const int textX = 140, thirdY = 110, lastY = 146, glyph = 10;
                const uint glint = 0xb48068, shadow = 0x243024;
                const int iconX = 282, iconY = 20, handX = 110;
                var original = Screens.Current[strip];
                Paint(new(iconX, iconY, glyph, glyph), glint);
                Paint(new(handX, lastY, glyph, glyph), shadow);
                Screens.Observe(top, bottom, frame++);
                Equal(original, Screens.Current[strip]);
                var shortStrip = Screens.Current[strip].Destination;
                const uint ink = 0x101010;
                Paint(new(textX, thirdY, glyph, glyph), ink);
                Screens.Observe(top, bottom, frame++);
                var tall = Screens.Current[strip].Destination;
                Equal(true, tall.H > shortStrip.H);
                Equal(shortStrip.Y + shortStrip.H, tall.Y + tall.H);
                Paint(new(textX, lastY, glyph, glyph), blue);
                Screens.Observe(top, bottom, frame++);
                var full = Screens.Current[strip].Destination;
                Equal(true, full.H > tall.H);
                int delta = shortStrip.Y - full.Y;
                Equal(true, Screens.ToggleHint(buttonX, buttonY - delta));
                Equal(true, Screens.Map(exitX, exitY - delta, out x, out y));
                Equal((touchX, touchY), ((int)x, (int)y));
                Equal(true, Screens.ToggleHint(buttonX, buttonY));
                Paint(PAPER, tan);
                Screens.Observe(top, bottom, frame++);
                Equal(shortStrip, Screens.Current[strip].Destination);

                const int edge = 302, topEdge = 134, edgeWidth = 10, edgeHeight = 20, pixel = 1;
                Paint(new(edge, topEdge, edgeWidth, edgeHeight), ink);
                Paint(new(edge, topEdge, pixel, pixel), tan);
                Screens.Observe(top, bottom, frame++);
                Equal(false, Screens.Current[^1].Touch);
                Paint(PAPER, tan);
                Screens.Observe(top, bottom, frame++);
            }

            Screens.Expand = true;
            Equal(false, Screens.ToggleHint(buttonX, buttonY));
            Screens.Expand = false;
            Equal(true, Screens.ToggleHint(buttonX, buttonY));
            Array.Clear(bottom);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.ToggleHint(buttonX, buttonY));

            const uint magenta = 0xff55ff;
            const int left = 0, right = 280, beamY = 14, beamWidth = 40, beamHeight = 16;
            const int center = 1032, grab = 430, release = 640;
            const int target = 160, origin = 50, end = 200;
            Paint(EXIT, blue);
            Paint(new(left, beamY, beamWidth, beamHeight), magenta);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.Map(center, grab, out _, out _));
            Paint(new(right, beamY, beamWidth, beamHeight), magenta);
            Screens.Observe(top, bottom, frame++);
            Equal(!fire, Screens.SlingshotActive);
            Equal(!fire, Screens.Map(center, grab, out x, out y));
            if (fire) return;

            Equal((target, origin), ((int)x, (int)y));
            Equal(true, Screens.Map(center, release, out x, out y));
            Equal((target, end), ((int)x, (int)y));
            Screens.Expand = true;
            Equal(false, Screens.SlingshotActive);
            const int expandedCenter = 640, expandedGrab = 150;
            Equal(true, Screens.Map(expandedCenter, expandedGrab, out x, out y));
            Equal((target, origin), ((int)x, (int)y));
            Screens.Expand = false;
            Array.Clear(bottom);
            Screens.Observe(top, bottom, frame++);
            Equal(false, Screens.SlingshotActive);
            Equal(false, Screens.Map(center, grab, out _, out _));
        });
    }

    internal static void SlingshotStick()
    {
        const float neutral = 0, drift = .12f, partial = .5f, down = 1;
        const int settle = 20, center = 160, grab = 48, halfway = 133, pulled = 218;
        var drag = new Ctr.SlingshotDrag();
        bool Hold(float axis, int expected)
        {
            if (!drag.Sample(axis, true, out var x, out var y)) return false;

            Equal((center, expected), ((int)x, (int)y));
            return true;
        }

        void Advance(float axis) => Array.ForEach(Enumerable.Range(0, settle).ToArray(),
            sample => Equal(true, drag.Sample(axis, true, out _, out _)));

        Equal(false, drag.Sample(down, true, out _, out _));
        Equal(false, drag.Sample(drift, true, out _, out _));
        Equal(true, Hold(partial, grab));
        Advance(partial);
        Equal(true, Hold(partial, halfway));
        Advance(down);
        Equal(true, Hold(down, pulled));
        Equal(true, Hold(partial, pulled));
        Equal(false, drag.Sample(neutral, true, out _, out _));
        Equal(true, Hold(down, grab));
        Equal(false, drag.Sample(down, false, out _, out _));
        Equal(false, drag.Sample(down, true, out _, out _));
        Equal(false, drag.Sample(neutral, true, out _, out _));
        Equal(true, Hold(down, grab));
        Equal(false, drag.Sample(Ctr.SlingshotDrag.DISABLED, true, out _, out _));
        Equal(false, drag.Sample(down, true, out _, out _));
    }

    private static readonly Screens.Rect TABLET_EDGE = new(0, 0, 24, 240), TABLET_DIAL = new(48, 90, 224, 36);
    private static readonly Screens.Rect TABLET_LIGHT = new(150, 100, 20, 20), CABINET_SIDE = new(0, 0, 16, 160);
    private static readonly Screens.Rect LEFT_PAGE = new(0, 180, 60, 60), BACK = new(186, 180, 60, 60), RIGHT_PAGE = new(260, 180, 60, 60);

    internal static void CrystalStoryAndToys()
    {
        const int upper = 400, lower = 320, height = 240, start = 10000, timer = 180, rings = 805;
        const int width = 40, left = 40, panorama = 1200, preview = 800, previewIndex = 1, menu = 832;
        const int shopX = 640, shopY = 528, oldX = 1200;
        const ushort middleX = 160, middleY = 120;
        const uint white = 0xffffff, gold = 0xffb000, red = 0xf01808, blue = 0x2255ff, brass = 0xa34a16, light = 0x28e0ef;
        var top = new uint[upper * height];
        var bottom = new uint[lower * height];
        long frame = start;
        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        void Paint(Screens.Rect r, uint color) =>
            Array.ForEach(Enumerable.Range(r.Y, r.H).ToArray(), y => Array.Fill(bottom, color, y * lower + r.X, r.W));
        void Observe() => Screens.Observe(top, bottom, frame++);

        Array.Fill(top, white, timer, width);
        Array.Fill(top, gold, rings, width);
        Array.Fill(bottom, blue);
        Paint(TABLET_EDGE, brass);
        Observe();
        var story = Screens.Current;
        Equal(true, Screens.HighResolution);
        Equal(false, Screens.Widen);
        Equal(left, story[^1].Destination.X);
        Equal(panorama, story[^1].Destination.W);
        Equal(false, story[^1].Touch);
        Array.Clear(top);
        Observe();
        Equal(story, Screens.Current);
        Array.Clear(bottom);
        Paint(TABLET_DIAL, brass);
        Paint(TABLET_LIGHT, light);
        Observe();
        Equal(story, Screens.Current);

        Paint(CABINET_SIDE, red);
        Observe();
        Equal(false, Screens.HighResolution);
        Equal(true, Screens.Map(shopX, shopY, out var tx, out var ty));
        Equal((middleX, middleY), (tx, ty));
        Equal(false, Screens.Map(oldX, shopY, out _, out _));

        Array.Clear(bottom);
        Paint(LEFT_PAGE, blue);
        Paint(BACK, blue);
        Paint(RIGHT_PAGE, blue);
        Array.Fill(top, white, timer, width);
        Array.Fill(top, gold, rings, width);
        Observe();
        var grid = Screens.Current;
        Equal(preview, grid[previewIndex].Destination.W);
        Array.Fill(top, gold);
        const int redRow = 104, redHeight = 55;
        Array.Fill(top, red, upper * redRow, upper * redHeight);
        Observe();
        Equal(grid, Screens.Current);
        Array.Clear(top);
        Array.Clear(bottom);
        Paint(BACK, white);
        Observe();
        Equal(grid, Screens.Current);
        Array.Fill(top, gold);
        Array.Fill(top, red, upper * redRow, upper * redHeight);
        Array.Clear(bottom);
        const int wipeFrames = 45, menuFrames = 30;
        frame += wipeFrames;
        Observe();
        Equal(grid, Screens.Current);
        frame += menuFrames;
        Observe();
        Equal(menu, Screens.Current[^1].Destination.W);
        Paint(TABLET_DIAL, brass);
        Paint(TABLET_LIGHT, light);
        Observe();
        Equal(menu, Screens.Current[^1].Destination.W);
        CrystalDialogueTests.Verify(top, ref frame, story, grid);
    }
}
