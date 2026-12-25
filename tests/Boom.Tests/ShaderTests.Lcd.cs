using Boom.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private const string LCD_MODE = "lcd";
    private const int UPRIGHT = 0, ROTATED_SCALE = 2, PLAIN = 0, TILE = 6;
    private const int TOP_WIDTH = 400, LCD_HEIGHT = 240, BOTTOM_WIDTH = 320;
    private const int START_PIXEL = 0, PIXEL = 1, HALF = 2, CHANNELS = 4;
    private const int TOP_X = 32, TOP_Y = 24, INSET_X = 332, INSET_Y = 210, CROP_X = 60, CROP_Y = 30;
    private const int CROP_WIDTH = 160, CROP_HEIGHT = 100;
    private const uint BLACK = 0xFF000000, RED = 0xFF0000FF, GREEN = 0xFF00FF00, BLUE = 0xFFFF0000, GOLD = 0xFF00BDFF;
    private const int SUBTITLE = 4, INK_WIDTH = 6, INK_HEIGHT = 4, TEXT_WIDTH = 8, TEXT_HEIGHT = 32;
    private const int EDGE_COLUMN = 2, FIRST_BORDER_ROW = 10, GREEN_STEP = 2;
    private const uint GREEN_40 = 0xFF002800, GREEN_41 = 0xFF002900, GREEN_15 = 0xFF000F00;
    private static readonly LcdLayer[] LCD_LAYERS =
    [
        new(false, PLAIN, START_PIXEL, START_PIXEL, TOP_WIDTH, LCD_HEIGHT, TOP_X, TOP_Y, TOP_WIDTH, LCD_HEIGHT),
        new(true, SUBTITLE, START_PIXEL, START_PIXEL, INK_WIDTH, INK_HEIGHT, TOP_X, TOP_Y, TEXT_WIDTH, TEXT_HEIGHT),
        new(true, TILE, CROP_X, CROP_Y, CROP_WIDTH, CROP_HEIGHT, INSET_X, INSET_Y, CROP_WIDTH, CROP_HEIGHT)
    ];

    private static void _LcdReadback(string path) => _Compile(LcdShaders.VERTEX, LcdShaders.FRAGMENT, work =>
    {
        Array.ForEach(new[] { UPRIGHT, ROTATED_SCALE }, scale =>
        {
            using (var file = File.Create(Path.Combine(work.FullName, LcdReplay.FILE_NAME)))
                _WriteLcd(file, scale);
            _Run(work, path, LCD_MODE);
        });
        using (var file = File.Create(Path.Combine(work.FullName, LcdReplay.FILE_NAME)))
            _WriteScaledLcd(file);
        _Run(work, path, LCD_MODE);
        _TransferReadback(work, path);
    });

    private static byte[] _Image(int width, int height, Func<int, int, uint> pixel)
    {
        var colors = Enumerable.Range(START_PIXEL, width * height).Select(i => pixel(i % width, i / width)).ToArray();
        var bytes = new byte[colors.Length * CHANNELS];
        Buffer.BlockCopy(colors, START_PIXEL, bytes, START_PIXEL, bytes.Length);
        return bytes;
    }

    private static uint _Top(int x, int y) => (x < TOP_WIDTH / HALF, y < LCD_HEIGHT / HALF) switch
    {
        (true, true) => RED,
        (false, true) => GREEN,
        (true, false) => BLUE,
        _ => GOLD
    };

    private static uint _Touch(int x, int y)
    {
        if (y <= INK_HEIGHT)
            return x != START_PIXEL
                ? BLACK
                : y < GREEN_STEP
                    ? GREEN_40
                    : GREEN_41;

        return x < CROP_X + CROP_WIDTH / HALF
            ? BLUE
            : y < CROP_Y + CROP_HEIGHT / HALF
                ? RED
                : GREEN;
    }

    private static uint _Subtitle(int x, int y) => x switch
    {
        START_PIXEL => y < TEXT_HEIGHT / HALF ? GREEN_40 : GREEN_41,
        PIXEL => GREEN_15,
        EDGE_COLUMN when y >= FIRST_BORDER_ROW => BLACK,
        _ => RED
    };

    private static uint _ExpectedLcd(int x, int row)
    {
        const float center = .5f, radius = 23f;
        var y = ScreenLayout.CANVAS_HEIGHT - PIXEL - row;
        if (x >= TOP_X && x < TOP_X + TEXT_WIDTH && y >= TOP_Y && y < TOP_Y + TEXT_HEIGHT)
            return _Subtitle(x - TOP_X, y - TOP_Y);

        var u = x - INSET_X;
        var v = y - INSET_Y;
        var dx = Math.Max(START_PIXEL, Math.Max(radius - u - center, u + center - (CROP_WIDTH - radius)));
        var dy = Math.Max(START_PIXEL, Math.Max(radius - v - center, v + center - (CROP_HEIGHT - radius)));
        if (dx * dx + dy * dy <= radius * radius) return _Touch(CROP_X + u, CROP_Y + v);

        return x >= TOP_X && x < TOP_X + TOP_WIDTH && y >= TOP_Y && y < TOP_Y + LCD_HEIGHT
            ? _Top(x - TOP_X, y - TOP_Y) : BLACK;
    }

    private static void _WriteLcd(Stream stream, int scale)
    {
        var top = scale == UPRIGHT ? _Image(TOP_WIDTH, LCD_HEIGHT, _Top)
            : _Image(LCD_HEIGHT * scale, TOP_WIDTH * scale,
                (x, y) => _Top(TOP_WIDTH - PIXEL - y / scale, LCD_HEIGHT - PIXEL - x / scale));
        LcdReplay.Write(stream, scale, LCD_LAYERS, top, _Image(BOTTOM_WIDTH, LCD_HEIGHT, _Touch),
            _Image(ScreenLayout.CANVAS_WIDTH, ScreenLayout.CANVAS_HEIGHT, _ExpectedLcd));
    }

    internal static void LcdComposition()
    {
        const int header = 3 * sizeof(int), layer = 10 * sizeof(int);
        const int bottom = ScreenLayout.CANVAS_HEIGHT - PIXEL - INSET_Y;
        const int border = ScreenLayout.CANVAS_HEIGHT - PIXEL - TOP_Y - FIRST_BORDER_ROW;
        Equal(RED, _ExpectedLcd(TOP_X + EDGE_COLUMN, border + PIXEL));
        Equal(BLACK, _ExpectedLcd(TOP_X + EDGE_COLUMN, border));
        Equal(GOLD, _ExpectedLcd(INSET_X, bottom));
        Equal(BLUE, _ExpectedLcd(INSET_X + CROP_WIDTH / HALF - PIXEL, bottom));
        Equal(BLACK, _ExpectedLcd(START_PIXEL, START_PIXEL));
        using var stream = new MemoryStream();
        _WriteLcd(stream, UPRIGHT);
        const int pixels = (TOP_WIDTH + BOTTOM_WIDTH) * LCD_HEIGHT + ScreenLayout.CANVAS_WIDTH * ScreenLayout.CANVAS_HEIGHT;
        Equal((long)(header + layer * LCD_LAYERS.Length + pixels * CHANNELS), stream.Length);
    }
}
