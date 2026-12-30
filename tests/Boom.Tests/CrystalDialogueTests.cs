using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalDialogueTests
{
    private const uint KNUCKLES_PINK = 0xff998e, BLUE = 0x2255ff, WHITE = 0xffffff;
    private const int WIDTH = 400, HEIGHT = 240, LOWER = 320;
    private const int DIALOGUE_ROW = 188, DIALOGUE_HEIGHT = 8, GLOW_ROW = 105, GLOW_HEIGHT = 12;

    internal static void Verify(uint[] top, ref long frame, Screens.Layer[] story, Screens.Layer[] grid)
    {
        var bottom = new uint[LOWER * HEIGHT];
        Array.Fill(top, KNUCKLES_PINK, WIDTH * DIALOGUE_ROW, WIDTH * DIALOGUE_HEIGHT);
        Screens.Observe(top, bottom, frame++);
        Equal(story, Screens.Current);
        Array.Fill(top, BLUE);
        Array.Fill(top, WHITE, WIDTH * GLOW_ROW, WIDTH * GLOW_HEIGHT);
        Screens.Observe(top, bottom, frame++);
        Equal(grid, Screens.Current);
    }
}
