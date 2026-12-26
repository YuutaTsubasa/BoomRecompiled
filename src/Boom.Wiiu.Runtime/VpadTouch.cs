using static BitHelper;

namespace Boom.Wiiu;

internal static class VpadTouch
{
    // Rise of Lyric consumes calibrated 720p coordinates. The smaller DRC
    // framebuffer determines where the image is drawn, not where a tap lands.
    private const int WIDTH = 1280, HEIGHT = 720, X_SHIFT = 16, TOUCH_BIT = 30;

    internal static int Pack(float u, float v)
    {
        if (!(u >= 0 && u < 1 && v >= 0 && v < 1)) return 0;
        return Combine(Combine(SignedFlag(TOUCH_BIT), ShiftLeft((int)(u * WIDTH), X_SHIFT)), (int)(v * HEIGHT));
    }
}
