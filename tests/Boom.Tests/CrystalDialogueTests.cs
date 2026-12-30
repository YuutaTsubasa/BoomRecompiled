using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalDialogueTests
{
    private const uint KNUCKLES_PINK = 0xff998e, LOADING_CYAN = 0x00e3ff, BLUE = 0x2255ff, WHITE = 0xffffff;
    private const int WIDTH = 400, HEIGHT = 240, LOWER = 320;
    private const int DIALOGUE_ROW = 188, DIALOGUE_HEIGHT = 8, GLOW_ROW = 105, GLOW_HEIGHT = 12;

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
        Array.Fill(top, LOADING_CYAN);
        Screens.Observe(top, bottom, frame++);
        var loading = Screens.Current;
        Equal(false, loading.Any(layer => layer.Touch));
        Array.Fill(top, WHITE, WIDTH * GLOW_ROW, WIDTH * GLOW_HEIGHT);
        Screens.Observe(top, bottom, frame++);
        Equal(loading, Screens.Current);
        _CrystalBurrow(top, bottom, ref frame);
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
