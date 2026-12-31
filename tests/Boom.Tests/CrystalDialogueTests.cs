using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalDialogueTests
{
    private const uint KNUCKLES_PINK = 0xff998e, LOADING_CYAN = 0x00e3ff, BLUE = 0x2255ff, WHITE = 0xffffff;
    private const int WIDTH = 400, HEIGHT = 240, LOWER = 320;
    private const int DIALOGUE_ROW = 188, DIALOGUE_HEIGHT = 8, GLOW_ROW = 105, GLOW_HEIGHT = 12;

    internal static void ReplayExit()
    {
        const int exitX = 260, exitY = 184, buttonWidth = 60, gap = 32, start = 10200, reset = -100;
        const int subtitleRow = 24, subtitleLines = 12, wipe = 52, panorama = 1200;
        var top = new uint[WIDTH * HEIGHT];
        var bottom = new uint[LOWER * HEIGHT];
        var saved = (Screens.Mode, Screens.FireAndIce);
        var frame = (long)start;
        void Observe() => Screens.Observe(top, bottom, frame++);
        try
        {
            Screens.Mode = ScreenMode.Single;
            Screens.FireAndIce = false;
            void ShowExit() => Array.ForEach(Enumerable.Range(exitY, HEIGHT - exitY).ToArray(),
                y => Array.Fill(bottom, BLUE, LOWER * y + exitX, buttonWidth));
            Array.Fill(bottom, WHITE, LOWER * subtitleRow, LOWER * subtitleLines);
            ShowExit();
            Array.Fill(top, KNUCKLES_PINK, WIDTH * DIALOGUE_ROW, WIDTH * DIALOGUE_HEIGHT);
            Observe();
            Array.Clear(top);
            Observe();
            Equal(true, Screens.HighResolution);
            Array.Clear(bottom);
            Observe();
            frame += wipe;
            ShowExit();
            Array.Fill(bottom, WHITE, LOWER * subtitleRow, LOWER * subtitleLines);
            Observe();
            Equal(panorama, Screens.Current[^1].Destination.W);
            Screens.MovieFrame(frame);
            Observe();
            frame += gap;
            Observe();
            Equal(true, Screens.PlayingMovie);
            Equal(Screens.Style.Subtitle, Screens.Current[^1].Style);
            Array.Fill(bottom, WHITE);
            Observe();
            Equal(false, Screens.PlayingMovie);
            Screens.MovieFrame(frame);
            Observe();
            frame += gap;
            Array.Clear(bottom);
            Observe();
            Equal(false, Screens.PlayingMovie);
        }
        finally
        {
            Screens.MovieFrame(reset);
            (Screens.Mode, Screens.FireAndIce) = saved;
        }
    }

    internal static void Verify(uint[] top, ref long frame, Screens.Layer[] story, Screens.Layer[] grid)
    {
        var bottom = new uint[LOWER * HEIGHT];
        Array.Fill(top, KNUCKLES_PINK, WIDTH * DIALOGUE_ROW, WIDTH * DIALOGUE_HEIGHT);
        Screens.Observe(top, bottom, frame++);
        Equal(story, Screens.Current);
        Equal(true, Screens.HighResolution);
        Equal(false, Screens.Widen);
        Screens.Linked = true;
        Equal(false, Screens.HighResolution);
        Screens.Linked = false;
        Screens.Mode = ScreenMode.SideBySide;
        Equal(false, Screens.HighResolution);
        Screens.Mode = ScreenMode.Single;
        Array.Fill(top, BLUE);
        Array.Fill(top, WHITE, WIDTH * GLOW_ROW, WIDTH * GLOW_HEIGHT);
        Screens.Observe(top, bottom, frame++);
        Equal(grid, Screens.Current);
        _Pause(top, bottom, ref frame);
        const int clock = 180, clockWidth = 40, rings = 805, ringWidth = 35, afterResume = 16;
        const uint gold = 0xffb000;
        Array.Clear(top);
        Array.Fill(top, WHITE, clock, clockWidth);
        Array.Fill(top, gold, rings, ringWidth);
        Array.Fill(bottom, WHITE);
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Widen);
        Equal(false, Screens.Current.Any(layer => layer.Touch));
        Array.Clear(bottom);
        frame += afterResume;
        Array.Fill(top, LOADING_CYAN);
        Screens.Observe(top, bottom, frame++);
        var loading = Screens.Current;
        Equal(false, loading.Any(layer => layer.Touch));
        Array.Fill(top, WHITE, WIDTH * GLOW_ROW, WIDTH * GLOW_HEIGHT);
        Screens.Observe(top, bottom, frame++);
        Equal(loading, Screens.Current);
        _CrystalBurrow(top, bottom, ref frame);
    }

    private static void _Pause(uint[] top, uint[] bottom, ref long frame)
    {
        const int stage = 1280, wide = 1720, menuCenter = 976, wideCenter = 1306, middle = 360;
        const int first = 0, glow = 90, rays = 56, shadow = 168, guide = 52, artwork = 300, corner = 704, edge = 156;
        const ushort touchX = 160, touchY = 120;
        const uint navy = 0x102355;
        var original = Screens.ViewWidth;
        try
        {
            Screens.ViewWidth = stage;
            Array.Fill(top, WHITE, WIDTH * glow, WIDTH * rays);
            Array.Clear(top, WIDTH * shadow, WIDTH * (HEIGHT - shadow));
            Screens.Observe(top, bottom, frame++);
            var pause = Screens.Current;
            Equal(Screens.Style.PauseArt, pause.First().Style);
            Equal(Screens.Style.PauseMenu, pause.Last().Style);
            Equal(false, Screens.Map(artwork, middle, out _, out _));
            Equal(false, Screens.Map(corner, edge, out _, out _));
            Equal(true, Screens.Map(menuCenter, middle, out var x, out var y));
            Equal((touchX, touchY), (x, y));

            Array.Fill(top, WHITE);
            Screens.Observe(top, bottom, frame++);
            Equal(pause, Screens.Current);
            Screens.ViewWidth = wide;
            Equal(true, Screens.Map(wideCenter, middle, out x, out y));
            Equal((touchX, touchY), (x, y));
            Array.Clear(top);
            Array.Fill(top, navy, first, WIDTH * guide);
            Screens.Observe(top, bottom, frame++);
            Equal(Screens.Style.MoveGuide, Screens.Current.First().Style);
            Equal(pause.Last(), Screens.Current.Last());
            Screens.Expand = true;
            Equal(Screens.Style.Plain, Screens.Current.Last().Style);
            Screens.Expand = false;
            Screens.Mode = ScreenMode.SideBySide;
            Equal(Screens.Style.Plain, Screens.Current.Last().Style);
        }
        finally
        {
            Screens.Expand = false;
            Screens.Mode = ScreenMode.Single;
            Screens.ViewWidth = original;
        }
    }

    private static void _CrystalBurrow(uint[] top, uint[] bottom, ref long frame)
    {
        const int first = 0, signHeight = 46, start = 85, rows = 28, column = 58, size = 26;
        const int centerX = 1064, centerY = 160, previousY = 528;
        const ushort middleX = 160, middleY = 120;
        const uint wood = 0xa34a16, shard = 0xfc28ee;
        Array.Clear(top);
        Array.Clear(bottom);
        Array.Fill(bottom, wood, first, LOWER * signHeight);
        Screens.Observe(top, bottom, frame++);
        var map = Screens.Current;
        Equal(true, Screens.Map(centerX, previousY, out _, out _));
        Array.ForEach(Enumerable.Range(start, rows).ToArray(), row =>
            Array.Fill(bottom, shard, row * LOWER + column, size));
        Screens.Observe(top, bottom, frame++);
        Equal(true, Screens.Map(centerX, centerY, out var x, out var y));
        Equal((middleX, middleY), (x, y));
        Equal(false, Screens.Map(centerX, previousY, out _, out _));
        Array.Clear(bottom, start * LOWER, rows * LOWER);
        Screens.Observe(top, bottom, frame++);
        Equal(map, Screens.Current);
    }
}
