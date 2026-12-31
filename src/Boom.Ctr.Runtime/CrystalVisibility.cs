namespace Boom.Ctr;

internal static class CrystalVisibility
{
    internal const uint PERSPECTIVE_RETURN = 0x23D11C;
    private const uint SCENE_RETURN = 0x125014, CAMERA = 0x23D0B8, PERSPECTIVE = 0x18C3D4;
    private const int ASPECT = 1, FAR = 3;
    private const float TOP_ASPECT = 400f / 240f, HUD_FAR = 100f, NATIVE_SCALE = 1f;

    private static bool _enabled;

    internal static void Configure(bool crystal, uint[] addresses) =>
        _enabled = crystal &&
            Array.BinarySearch(addresses, CAMERA) >= 0 && Array.BinarySearch(addresses, PERSPECTIVE) >= 0;

    internal static void Adjust(Cpu cpu, uint caller)
    {
        if (!_enabled || caller != SCENE_RETURN || !ScreenComposition.Widen ||
            cpu.Fs(ASPECT) != TOP_ASPECT || cpu.Fs(FAR) == HUD_FAR) return;

        var scale = ScreenComposition.Projection;
        if (scale >= NATIVE_SCALE) return;

        cpu.SetFs(ASPECT, TOP_ASPECT / scale);
    }
}
