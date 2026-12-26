using Boom.Ctr;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private const int MAP_X = 24, MAP_Y = 18, MAP_WIDTH = 912, MAP_HEIGHT = 684;
    private const int WEIGHTS = 256;
    private const uint GRAY = 0x010101;
    private static readonly LcdLayer[] SCALED_LAYERS =
    [
        new(true, PLAIN, START_PIXEL, START_PIXEL, BOTTOM_WIDTH, LCD_HEIGHT, MAP_X, MAP_Y, MAP_WIDTH, MAP_HEIGHT)
    ];

    private static int _Stripe(int x, int y)
    {
        const int horizontal = 137, vertical = 197;
        return (x * horizontal + y * vertical) % WEIGHTS;
    }

    private static (int First, int Second, int Weight) _Samples(int pixel, int source, int destination)
    {
        const double center = 0.5;
        var at = Math.Clamp((pixel + center) * source / destination - center, START_PIXEL, source - PIXEL);
        var first = (int)at;
        const int cubic = 3;
        var fraction = at - first;
        var strength = Math.Max(START_PIXEL, PIXEL - (double)source / destination);
        var eased = fraction * fraction * (cubic - HALF * fraction);
        var weight = fraction + (eased - fraction) * strength;
        return (first, Math.Min(first + PIXEL, source - PIXEL), (int)Math.Round(weight * WEIGHTS));
    }

    private static uint _ScaledPixel(int x, int row)
    {
        var u = x - MAP_X;
        var v = ScreenLayout.CANVAS_HEIGHT - PIXEL - row - MAP_Y;
        if (u < START_PIXEL || u >= MAP_WIDTH || v < START_PIXEL || v >= MAP_HEIGHT) return BLACK;

        var (left, right, wx) = _Samples(u, BOTTOM_WIDTH, MAP_WIDTH);
        var (top, bottom, wy) = _Samples(v, LCD_HEIGHT, MAP_HEIGHT);
        int Row(int y) => _Stripe(left, y) * (WEIGHTS - wx) + _Stripe(right, y) * wx;
        var total = Row(top) * (WEIGHTS - wy) + Row(bottom) * wy;
        const int denominator = WEIGHTS * WEIGHTS;
        return BLACK + GRAY * (uint)((total + denominator / HALF) / denominator);
    }

    private static void _WriteScaledLcd(Stream stream) =>
        LcdReplay.Write(stream, UPRIGHT, SCALED_LAYERS,
            _Image(TOP_WIDTH, LCD_HEIGHT, _Top),
            _Image(BOTTOM_WIDTH, LCD_HEIGHT, (x, y) => BLACK + GRAY * (uint)_Stripe(x, y)),
            _Image(ScreenLayout.CANVAS_WIDTH, ScreenLayout.CANVAS_HEIGHT, _ScaledPixel));
}
