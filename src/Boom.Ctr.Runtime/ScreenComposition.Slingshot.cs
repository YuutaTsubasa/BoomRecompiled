namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static readonly Rect BEAM_LEFT = new(0, 0, 48, 120), BEAM_RIGHT = new(272, 0, 48, 120);
    private const int BEAM_LIGHT = 175, BEAM_TINT = 46, BEAM_SAMPLES = 48;

    internal static bool SlingshotActive => !Expand && _scene == SLINGSHOT;

    private static bool _Beam(uint p) =>
        Math.Min(_Red(p), _BlueChannel(p)) > Math.Max(BEAM_LIGHT, _Green(p) + BEAM_TINT);

    private static bool _SlingshotVisible(uint[] bottom) =>
        Count(bottom, BOTTOM.W, BEAM_LEFT, _Beam) >= BEAM_SAMPLES &&
        Count(bottom, BOTTOM.W, BEAM_RIGHT, _Beam) >= BEAM_SAMPLES;
}
