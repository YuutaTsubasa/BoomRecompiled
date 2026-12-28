namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    private const float IDENTITY = 1, HALF = .5f, DOUBLE = 2;
    private const int HUD_BANK = 1, TRANSLATE_X = 3, TRANSLATE_Y = 7, ROW_W = 15, MATRIX_BYTES = 64;
    private const int SCREEN_QUAD = 4, SINGLE_BANK = 1;
    private static float _viewWidth = Display.WIDTH;
    private static bool _projected;
    private static SubtitleBatch _subtitles;
    internal static volatile bool WideTv;

    private const int NO_BANK = -1, WORLD_BANK = 2, SKINNED_BANK = 3, CAMERA_X = 40, CAMERA_Y = 41, CAMERA_Z = 42, CAMERA_W = 43;
    private const int ORTHO_DEPTH = 10;
    private const string X_ROW = "vu{0}[10].x", Y_ROW = "vu{0}[11].x", W_ROW = "vu{0}[13].x";

    private static bool _TvViewport(GpuState state) =>
        _viewWidth != Display.WIDTH && state.VpW == Display.WIDTH && state.VpH == Display.HEIGHT;

    private static int _ProjectionBank(string source)
    {
        if (!VideoOptions.Widescreen) return NO_BANK;

        bool Camera(int bank) => source.Contains(string.Format(X_ROW, bank)) && source.Contains(string.Format(Y_ROW, bank))
            && source.Contains(string.Format(W_ROW, bank));
        if (Camera(WORLD_BANK)) return WORLD_BANK;

        return Camera(SKINNED_BANK) ? SKINNED_BANK : NO_BANK;
    }

    private static void _WidenCamera(float* uniforms)
    {
        var scale = Display.WIDTH / _viewWidth;
        uniforms[CAMERA_X] *= scale;
        uniforms[CAMERA_Y] *= scale;
        uniforms[CAMERA_Z] *= scale;
        uniforms[CAMERA_W] *= scale;
        _projected = true;
    }

    private static void _SetView(GpuState state, GlProgram prog, DrawRange range, int* strides, int* bases)
    {
        const int slot = ShaderDecompiler.VIEW_SLOT;
        if (prog.Vs.VertexBuffers.Contains(slot)) return;

        var (scale, offset) = prog.ProjectionBank == NO_BANK ? _Projection(state, prog.Vs, range) : (IDENTITY, EMPTY);
        strides[slot] = BitConverter.SingleToInt32Bits(scale);
        bases[slot] = BitConverter.SingleToInt32Bits(offset);
    }

    private static bool _Subtitle(GpuState state, DrawRange range)
    {
        var texture = state.PsTex[0];
        var stride = state.VbStride[0];
        const int descriptorBytes = 64;
        if (!SubtitleBatch.Panel(stride, range.Count) || !_Valid(texture, descriptorBytes))
            return _subtitles.Continue(texture, stride);

        var surface = SurfaceDesc.Read(texture);
        return _subtitles.Begin(texture, surface.Width, surface.Height, surface.Format);
    }

    private static (float, float) _Projection(GpuState state, ShaderDecompiler.StageInfo vs, DrawRange range)
    {
        if (!_TvViewport(state)) return (IDENTITY, EMPTY);

        var scale = Display.WIDTH / _viewWidth;
        if (range.Count > SCREEN_QUAD && (state.DepthTest || vs.UniformBanks.Length > SINGLE_BANK))
        {
            _projected = true;
            return (scale, EMPTY);
        }

        if (!_projected || vs.UniformBanks is not [HUD_BANK] ||
            !_Valid(state.VsUbAddr[HUD_BANK], MATRIX_BYTES) || state.VsUbSize[HUD_BANK] < MATRIX_BYTES)
            return (IDENTITY, EMPTY);

        var matrix = (float*)(M.Base + state.VsUbAddr[HUD_BANK]);
        var x = (matrix[TRANSLATE_X] + IDENTITY) * Display.WIDTH * HALF;
        var y = (IDENTITY - matrix[TRANSLATE_Y]) * Display.HEIGHT * HALF;
        if (matrix[ROW_W] != IDENTITY || matrix[ORTHO_DEPTH] != EMPTY) return (IDENTITY, EMPTY);

        if (_Subtitle(state, range)) return (scale, EMPTY);

        var anchor = WideView.Anchor(x, y, _viewWidth, Display.HEIGHT);
        var offset = (anchor.X - x) * DOUBLE / _viewWidth + scale - IDENTITY;
        return (scale, offset);
    }
}
