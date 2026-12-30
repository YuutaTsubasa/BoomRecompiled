using Boom.Launcher;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    internal static int PhotoWidth => WideTv ? (int)MathF.Round(_viewWidth * RenderQuality.CURRENT.Television) : Display.WIDTH * RenderQuality.CURRENT.Television;
    private static uint _tvAddress;
    private static bool _collectPhoto, _worldSeen;
    private static uint[]? _cleanFrame;

    private static uint[] _ReadPixels(GlSurface surface)
    {
        var pixels = new uint[surface.RenderWidth * surface.RenderHeight];
        fixed (uint* p = pixels)
            Gl.GetTextureImage(surface.Tex, EMPTY, Gl.BGRA, Gl.UNSIGNED_BYTE, pixels.Length * WORD_BYTES, p);
        return pixels;
    }

    private static void _BeforeInterface(GpuState state, GlProgram program)
    {
        if (_cleanFrame != null) return;

        if (program.ProjectionBank != NO_BANK) _worldSeen = true;
        if (!_worldSeen || state.DepthTest || state.BlendEnableMask == EMPTY ||
            state.Color[0] is not { } color || color.Surface.Image != _tvAddress ||
            program.Vs.UniformBanks is not [HUD_BANK] || !_Valid(state.VsUbAddr[HUD_BANK], MATRIX_BYTES) ||
            state.VsUbSize[HUD_BANK] < MATRIX_BYTES) return;

        var matrix = (float*)(M.Base + state.VsUbAddr[HUD_BANK]);
        if (matrix[ROW_W] != IDENTITY || matrix[ORTHO_DEPTH] != EMPTY) return;

        if (Surfaces.Target(color) is not { Target: Gl.TEXTURE_2D } target ||
            !PhotoFrame.Valid(target.RenderWidth, target.RenderHeight)) return;

        _cleanFrame = _ReadPixels(target);
    }
}
