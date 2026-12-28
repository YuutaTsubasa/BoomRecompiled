using static BitHelper;

namespace Boom.Wiiu;

internal struct VpadTouch
{
    internal const int RELEASED = 0;
    private const int CALIBRATED_WIDTH = 1280, CALIBRATED_HEIGHT = 720, X_SHIFT = 16, TOUCH_BIT = 30;
    private const int X_MASK = 0x3fff;
    private const float NORMALIZED_LIMIT = 1;
    private int _lastPosition;

    internal (ushort X, ushort Y, bool Pressed) Read(int touch)
    {
        if (touch != RELEASED) _lastPosition = touch;
        return ((ushort)Extract(_lastPosition, X_SHIFT, X_MASK), (ushort)_lastPosition, touch != RELEASED);
    }

    internal static bool InBounds(float u, float v) =>
        u >= 0 && u < NORMALIZED_LIMIT && v >= 0 && v < NORMALIZED_LIMIT;

    internal static int Pack(float u, float v)
    {
        if (!InBounds(u, v)) return RELEASED;

        int x = (int)(u * CALIBRATED_WIDTH), y = (int)(v * CALIBRATED_HEIGHT);
        return Combine(Combine(SignedFlag(TOUCH_BIT), ShiftLeft(x, X_SHIFT)), y);
    }
}
