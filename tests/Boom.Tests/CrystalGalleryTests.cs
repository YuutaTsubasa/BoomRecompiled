using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CrystalGalleryTests
{
    private const int TOP = 400, BOTTOM = 320, HEIGHT = 240, FIRST_FRAME = 10500, AFTER_WIPE = 90;
    private const int PREVIEW = 1, PREVIEW_WIDTH = 800, GRID_X = 832, FOOTER_Y = 180, BUTTON = 60;
    private const int BACK = 186, NEXT = 260, FIRST = 0;
    private const uint BLUE = 0x2255ff, RED = 0xf01808, ORANGE = 0xf97a0a, WHITE = 0xffffff;
    private static readonly Screens.Rect FIVE = new(254, 2, 58, 54);
    private static readonly Screens.Rect SEVEN = new(68, 60, 56, 55), EIGHT = new(132, 60, 56, 55);
    private static readonly Screens.Rect PLAY = new(76, 80, 40, 32);
    private static readonly Screens.Rect CHOICES = new(0, 80, 320, 80), SIGN = new(0, 0, 320, 46);
    private static readonly Screens.Rect PLANK = new(0, 170, 320, 40), MIDDLE = new(115, 80, 90, 80);
    private static readonly Screens.Rect SLIDING_EDGE = new(0, 80, 76, 80);
    private const int WIPE = 24, MAP_X = 808;
    private const uint WOOD = 0xa34a16;

    internal static void UnlockedGrid()
    {
        var top = new uint[TOP * HEIGHT];
        var bottom = new uint[BOTTOM * HEIGHT];
        var frame = (long)FIRST_FRAME;
        var saved = (Screens.FireAndIce, Screens.Mode);
        void Paint(Screens.Rect box, uint color) =>
            Array.ForEach(Enumerable.Range(box.Y, box.H).ToArray(), y => Array.Fill(bottom, color, BOTTOM * y + box.X, box.W));
        void Observe() => Screens.Observe(top, bottom, frame++);
        try
        {
            Screens.FireAndIce = false;
            Screens.Mode = ScreenMode.Single;
            Paint(SIGN, WOOD);
            Paint(PLANK, WOOD);
            Paint(CHOICES, BLUE);
            Observe();
            Equal(GRID_X, Screens.Current[^1].Destination.X);
            Paint(SLIDING_EDGE, WOOD);
            Paint(PLAY, WHITE);
            Observe();
            Equal(GRID_X, Screens.Current[^1].Destination.X);
            Paint(CHOICES, BLUE);
            Paint(MIDDLE, WOOD);
            Observe();
            Equal(MAP_X, Screens.Current[^1].Destination.X);
            Paint(MIDDLE, BLUE);
            Observe();
            Equal(GRID_X, Screens.Current[^1].Destination.X);
            Array.Clear(bottom);
            frame += WIPE;
            Observe();
            Equal(GRID_X, Screens.Current[^1].Destination.X);
            Array.ForEach(new[] { FIRST, BACK, NEXT }, x => Paint(new(x, FOOTER_Y, BUTTON, BUTTON), BLUE));
            Paint(FIVE, BLUE);
            Paint(SEVEN, ORANGE);
            Paint(EIGHT, RED);
            Observe();
            var grid = Screens.Current;
            Equal(PREVIEW_WIDTH, grid[PREVIEW].Destination.W);
            Equal(GRID_X, grid[^1].Destination.X);
            Paint(PLAY, WHITE);
            frame += AFTER_WIPE;
            Observe();
            Equal(grid, Screens.Current);
            Paint(PLAY, ORANGE);
            frame += AFTER_WIPE;
            Observe();
            Equal(grid, Screens.Current);
            Array.Fill(bottom, BLUE);
            frame += AFTER_WIPE;
            Observe();
            Equal(false, grid == Screens.Current);
        }
        finally
        {
            Array.Clear(bottom);
            frame += AFTER_WIPE;
            Observe();
            (Screens.FireAndIce, Screens.Mode) = saved;
        }
    }
}
