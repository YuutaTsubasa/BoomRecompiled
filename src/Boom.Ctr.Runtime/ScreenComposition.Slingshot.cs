namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static readonly Rect BEAM_LEFT = new(0, 0, 48, 120), BEAM_RIGHT = new(272, 0, 48, 120);
    private static readonly Rect LAUNCHER_HOUSING = new(0, 35, 60, 66);
    private const int BEAM_LIGHT = 175, BEAM_TINT = 46, BEAM_SAMPLES = 48;
    private const int METAL_BLUE_MIN = 20, METAL_BLUE_MAX = 132, HOUSING_SAMPLES = 100;

    internal static bool SlingshotActive => !Expand && _scene == SLINGSHOT;

    private static bool _Beam(uint p) =>
        Math.Min(_Red(p), _BlueChannel(p)) > Math.Max(BEAM_LIGHT, _Green(p) + BEAM_TINT);

    private static bool _SlingshotVisible(uint[] bottom) =>
        Count(bottom, BOTTOM.W, BEAM_LEFT, _Beam) >= BEAM_SAMPLES &&
        Count(bottom, BOTTOM.W, BEAM_RIGHT, _Beam) >= BEAM_SAMPLES;

    private static Layer[]? _MapSlingshot(uint[] bottom, bool controls)
    {
        if (FireAndIce || Mode != ScreenMode.Single || Linked || controls) return null;

        var back = Count(bottom, BOTTOM.W, EXIT, _Blue) > EXIT_BLUE_MIN;
        if (back && _SlingshotVisible(bottom)) return SLINGSHOT;

        if (_scene != SLINGSHOT && _scene != SLINGSHOT_FLIGHT) return null;

        static bool Metal(uint p) => _BlueChannel(p) is > METAL_BLUE_MIN and < METAL_BLUE_MAX && _BlueChannel(p) > _Red(p);
        if (Count(bottom, BOTTOM.W, LAUNCHER_HOUSING, Metal, COARSE) < HOUSING_SAMPLES) return null;

        return back ? SLINGSHOT : SLINGSHOT_FLIGHT;
    }
}
