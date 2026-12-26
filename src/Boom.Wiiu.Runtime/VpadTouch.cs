using static BitHelper;

namespace Boom.Wiiu;

internal struct VpadTouch
{
    // Rise of Lyric consumes calibrated 720p coordinates. The smaller DRC
    // framebuffer determines where the image is drawn, not where a tap lands.
    private const int WIDTH = 1280, HEIGHT = 720, X_SHIFT = 16, TOUCH_BIT = 30;
    private const int X_MASK = 0x3fff;
    private int _last;

    internal (ushort X, ushort Y, bool Pressed) Read(int touch)
    {
        // AVA checks where a tap ends. Releasing at (0, 0) cancels the tap.
        if (touch != 0) _last = touch;
        return ((ushort)Extract(_last, X_SHIFT, X_MASK), (ushort)_last, touch != 0);
    }

    internal static int Pack(float u, float v)
    {
        if (!(u >= 0 && u < 1 && v >= 0 && v < 1)) return 0;
        return Combine(Combine(SignedFlag(TOUCH_BIT), ShiftLeft((int)(u * WIDTH), X_SHIFT)), (int)(v * HEIGHT));
    }
}
