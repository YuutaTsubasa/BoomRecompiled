using System.Runtime.InteropServices;
using static BitHelper;
using Boom.Graphics;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private const int MAX_REPLAYS = 48, MIN_COVERAGE = 256, REPLAY_LIMIT = 2048;
    private const string REPLAY_FLAG = "BOOM_PICA_REPLAY", REPLAY_DIRECTORY = "pica-replay", REPLAY_ON = "1", WORK = "__work__";
    private const uint CLEAR_PIXEL = 0, FILTER_BITS = 6, BORDER = 0;
    private const int DONE = 0;
    private const string REPLAY_VERTEX = "draw.vert", REPLAY_FRAGMENT = "draw.frag";
    private const string REPLAY_LOG = "[replay] captured {0} vertices at {1}x{2}";
    private static readonly string? MODE = Environment.GetEnvironmentVariable(REPLAY_FLAG);
    private const string MULTI_MODE = "multi", SAMPLER_MODE = "samplers";
    private const string LIGHT_MODE = "lighting", LIGHT_SEQUENCE = "lit-sequence", TRANSITION_MODE = "lit-transition";
    private const int MAX_LIGHT_CANDIDATES = 128;
    private static readonly bool LIGHT_RUN = MODE is LIGHT_SEQUENCE or TRANSITION_MODE;
    private static readonly int BUDGET = LIGHT_RUN ? MAX_LIGHT_CANDIDATES : MAX_REPLAYS;
    private static readonly bool LIT = LIGHT_RUN || MODE == LIGHT_MODE;
    private static readonly bool KEEP_SAMPLERS = LIT || MODE is MULTI_MODE or SAMPLER_MODE;
    private static int _attemptsLeft = (KEEP_SAMPLERS || MODE is REPLAY_ON or PAIR_MODE or DEPTH_PAIR_MODE or SEQUENCE_MODE) &&
        Environment.CurrentDirectory.Split(Path.DirectorySeparatorChar).Contains(WORK) &&
        !Directory.Exists(REPLAY_DIRECTORY) ? BUDGET : DONE;
    private static readonly (uint Texture, int Width, int Height)[] REPLAY_TEXTURES = new (uint, int, int)[CUBE_UNIT];
    private static readonly int[] REPLAY_UNITS = [UNIT_A, UNIT_B, UNIT_C];

    static partial void _ReplayTexture(int unit, uint texture, int width, int height) =>
        REPLAY_TEXTURES[unit] = (texture, width, height);

    private static bool _ActiveUnit(int unit) => Extract(REGS[TEXTURE_CONFIG], unit, FLAG) != 0;

    private static bool _SupportedUnit(int index)
    {
        const uint opaqueBlack = 0xFF000000;
        if (!_ActiveUnit(index)) return true;

        var unit = UNITS[index];
        var param = REGS[unit.Param];
        if (index == UNIT_A && Extract(param, TYPE_SHIFT, TYPE_MASK) != 0) return false;

        if (REPLAY_TEXTURES[index].Texture == _emptyTex) return false;

        bool UsesBorder(int shift) => Extract(param, shift, WRAP_MASK) is BORDER_MODE or BORDER_ALT;
        return !KEEP_SAMPLERS || !UsesBorder(WRAP_S_SHIFT) && !UsesBorder(WRAP_T_SHIFT) ||
            REGS[unit.Border] is CLEAR_PIXEL or opaqueBlack or uint.MaxValue;
    }

    private static bool _CanReplay(int count, int width, int height) =>
        _attemptsLeft > 0 && (LIT || !MenuStartup.Waiting) && count <= MAX_VERTICES && width <= REPLAY_LIMIT && height <= REPLAY_LIMIT &&
        (LIGHT_RUN || PicaLighting.Enabled(REGS) == LIT) && _SupportedUnits();

    private static bool _SupportedUnits()
    {
        const int single = 1, multiple = 2;
        if (!KEEP_SAMPLERS) return Mask(REGS[TEXTURE_CONFIG], TYPE_MASK) == FLAG && _SupportedUnit(UNIT_A);

        var required = MODE == MULTI_MODE ? multiple : single;
        return REPLAY_UNITS.Count(_ActiveUnit) >= required && REPLAY_UNITS.All(_SupportedUnit);
    }

    private static ReplayTexture _CaptureUnit(int index)
    {
        const uint parameters = 0x7706;
        var unit = UNITS[index];
        var (texture, w, h) = REPLAY_TEXTURES[index];
        return new(index, w, h, Mask(REGS[unit.Param], parameters), REGS[unit.Border], _Pixels(texture, w, h));
    }

    private static void _WriteDraw(Stream stream, PicaReplay draw, int[]? indices, int min, byte[] pixels)
    {
        if (KEEP_SAMPLERS)
        {
            var textures = REPLAY_UNITS.Where(_ActiveUnit).Select(_CaptureUnit).ToArray();
            ReplayLighting? lighting = PicaLighting.Enabled(REGS) ? new(PicaLighting.DATA, PicaLighting.LUT) : null;
            draw.WriteTextures(stream, _vertexData, indices, min, VS_DATA, FS_DATA, textures, pixels, lighting);
            return;
        }

        var (texture, w, h) = REPLAY_TEXTURES[UNIT_A];
        draw.Write(stream, _vertexData, indices, min, VS_DATA, FS_DATA, _Pixels(texture, w, h), pixels);
    }

    static partial void _ReplayDraw(int[]? indices, int min, int count, uint topology, uint target, int width, int height)
    {
        if (MODE is not (REPLAY_ON or MULTI_MODE or LIGHT_MODE) || !_CanReplay(count, width, height)) return;

        const int minimumLitCoverage = 128;
        var minimum = LIT ? minimumLitCoverage : MIN_COVERAGE;
        _attemptsLeft--;
        var reference = _Reference(indices, min, count, topology, target, width, height);
        var colors = MemoryMarshal.Cast<byte, uint>(reference);
        var first = colors.IndexOfAnyExcept(CLEAR_PIXEL);
        if (first < 0 || colors.Length - colors.Count(CLEAR_PIXEL) < minimum || colors.IndexOfAnyExcept(CLEAR_PIXEL, colors[first]) < 0) return;

        _attemptsLeft = DONE;
        Directory.CreateDirectory(REPLAY_DIRECTORY);
        File.WriteAllText(Path.Combine(REPLAY_DIRECTORY, REPLAY_VERTEX), VS_SOURCES[_lastVsKey]);
        File.WriteAllText(Path.Combine(REPLAY_DIRECTORY, REPLAY_FRAGMENT), PicaFragment.Generate(REGS));
        var (_, w, h) = REPLAY_TEXTURES[UNIT_A];
        using var file = File.Open(Path.Combine(REPLAY_DIRECTORY, PicaReplay.FILE_NAME), FileMode.CreateNew);
        _WriteDraw(file, new(width, height, w, h, topology, count, _Filters()), indices, min, reference);
        Runtime.Log(string.Format(REPLAY_LOG, count, width, height));
    }

    private static uint _Filters() => Mask(REGS[UNITS[UNIT_A].Param], FILTER_BITS);

    private static byte[] _Pixels(uint texture, int width, int height)
    {
        var bytes = new byte[width * height * RGBA_BYTES];
        fixed (byte* p = bytes) Gl.GetTextureImage(texture, BASE_LEVEL, Gl.RGBA, Gl.UNSIGNED_BYTE, bytes.Length, p);
        return bytes;
    }

    private static void _ReadDepth(uint texture, uint[] packed)
    {
        fixed (uint* p = packed) Gl.GetTextureImage(texture, BASE_LEVEL, Gl.DEPTH_STENCIL, Gl.UNSIGNED_INT_24_8, packed.Length * WORD_BYTES, p);
    }

    private static byte[] _Reference(int[]? indices, int min, int count, uint topology, uint target, int width, int height, byte[]? initial = null, DepthPass? depth = null)
    {
        const uint noAttachment = 0;
        uint color, fbo, z = noAttachment;
        Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &color);
        Gl.CreateFramebuffers(GL_COUNT, &fbo);
        try
        {
            Gl.TextureStorage2D(color, LEVELS, Gl.RGBA8, width, height);
            Gl.NamedFramebufferTexture(fbo, Gl.COLOR_ATTACHMENT0, color, BASE_LEVEL);
            Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, fbo);
            if (depth == null)
            {
                Gl.Disable(Gl.DEPTH_TEST);
                Gl.Disable(Gl.STENCIL_TEST);
                Gl.Disable(Gl.CULL_FACE);
            }
            else
            {
                Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &z);
                Gl.TextureStorage2D(z, LEVELS, Gl.DEPTH24_STENCIL8, width, height);
                fixed (uint* p = depth.Initial) Gl.TextureSubImage2D(z, BASE_LEVEL, ORIGIN, ORIGIN, width, height, Gl.DEPTH_STENCIL, Gl.UNSIGNED_INT_24_8, p);
                Gl.NamedFramebufferTexture(fbo, Gl.DEPTH_STENCIL_ATTACHMENT, z, BASE_LEVEL);
            }

            if (!KEEP_SAMPLERS) Gl.BindSampler(UNIT_A, _Sampler(_Filters(), BORDER));
            if (initial == null)
            {
                Gl.Viewport(ORIGIN, ORIGIN, width, height);
                Gl.Disable(Gl.SCISSOR_TEST);
                Gl.Disablei(Gl.BLEND, ATTACHMENT);
                Gl.ColorMaski(ATTACHMENT, ENABLED, ENABLED, ENABLED, ENABLED);
                var zero = stackalloc float[VEC_SIZE];
                new Span<float>(zero, VEC_SIZE).Clear();
                Gl.ClearNamedFramebufferfv(fbo, Gl.COLOR, ATTACHMENT, zero);
            }
            else
            {
                fixed (byte* p = initial) Gl.TextureSubImage2D(color, BASE_LEVEL, ORIGIN, ORIGIN, width, height, Gl.RGBA, Gl.UNSIGNED_BYTE, p);
            }

            _Submit(indices, min, count, topology, false, out _);
            if (depth != null) _ReadDepth(z, depth.Output);

            return _Pixels(color, width, height);
        }
        finally
        {
            var unit = UNITS[UNIT_A];
            if (!KEEP_SAMPLERS) Gl.BindSampler(UNIT_A, _Sampler(REGS[unit.Param], REGS[unit.Border]));
            Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, target);
            _ApplyState(width, height);
            Gl.DeleteFramebuffers(GL_COUNT, &fbo);
            Gl.DeleteTextures(GL_COUNT, &z);
            Gl.DeleteTextures(GL_COUNT, &color);
        }
    }
}
