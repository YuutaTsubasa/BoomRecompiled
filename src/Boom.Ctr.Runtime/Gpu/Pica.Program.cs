using static BitHelper;
using System.Runtime.InteropServices;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private ref struct WordHash(ReadOnlySpan<uint> words, ulong seed) : IPixelVisitor
    {
        private readonly ReadOnlySpan<uint> _words = words;
        public ulong Value = seed;
        public void Visit(int index) => Value = Xor(Value, _words[index]) * FNV_PRIME;
    }

    private struct OutputMap(byte[] result, uint mask) : IPixelVisitor
    {
        private int _next;

        public void Visit(int i)
        {
            if (Extract(mask, i, FLAG) == 0) return;

            var j = _next++;
            if (j >= SEMANTIC_COUNT) return;

            var sem = REGS[OUTPUT_BASE + j];
            var start = i * VEC_SIZE;
            result[start] = (byte)Mask(sem, SEMANTIC_MASK);
            result[start + 1] = (byte)Extract(sem, BYTE_BITS, SEMANTIC_MASK);
            result[start + Z] = (byte)Extract(sem, HALF_BITS, SEMANTIC_MASK);
            result[start + W] = (byte)Extract(sem, PACKED_BITS, SEMANTIC_MASK);
        }
    }

    private const ulong FNV_PRIME = 0x100000001B3;
    private const int SEMANTIC_COUNT = 7, OUTPUT_BASE = 0x50;
    private const ulong FNV_SEED = 0xCBF29CE484222325;
    private const int ENTRY_POINT = 0x2BA;
    private const ulong ENTRY_MIX = 0x9E3779B97F4A7C15;
    private const int OUTPUT_MIX = 31, UNLINKED = 0, SEMANTIC_MASK = 0x1F, OUTPUT_SLOTS = 64;
    private const int OUTPUT_MASK = 0x2BD, REGISTER_COUNT = 16, ASPECT_OFFSET = 101, VIEWPORT_X = 0x41;
    private const int SCREEN_HALF_WIDTH = 120, VIEWPORT_Y = 0x43, SCREEN_HALF_HEIGHT = 200;
    private const int DEFAULT_ASPECT = 1, X = 0, BOOL_OFFSET = 100;
    private const float HUD_DEPTH = 100f / 99f, HUD_EPSILON = .0005f, ORTHO_DEPTH = 1f / 99f;
    private const int BOOL_REGISTER = 0x2B0, VS_BINDING = 1, STAGE_COLOR = 3, COMBINER_BUFFER = 0xFD;
    private const int BUFFER_OFFSET = 24, DEPTH_SCALE = 0x4D, DEPTH_OFFSET = 0x4E, ALPHA_OFFSET = 28;
    private const int ALPHA_TEST = 0x104, SCALE_SLOT = 29, BIAS_SLOT = 30;
    private const float DEPTH_UNIT = 1f, ZERO_BIAS = 0f;
    private const int DEPTH_NATIVE = 0, DEPTH_CUSTOM = 1, DEPTH_SLOT = 31, DEPTH_MODE = 0x6D, FLAG = 1;
    private const int W_BUFFER = 2, TEX_SCALE_S0 = 32, TEX_SCALE_T0 = 33, TEX_SCALE_S1 = 34;
    private const int TEX_SCALE_T1 = 35;
    private const float UNIT_SCALE = 1f;
    private const int FS_BINDING = 2, START_OFFSET = 0, LIGHT_BINDING = 3, BASE_LEVEL = 0, ORIGIN = 0;
    private const int LUT_UNIT = 4;
    private const float CHANNEL_MAX = 255f;
    private const int INT_SLOTS = 16, INT_BASE = 0x2B1;

    private const string SHADER_DIRECTORY = "shaders";
    private const string VERTEX_DUMP = "shaders/vs_{0:X16}.vert";
    private const string VERTEX_HEADER = "// frame {0}\n{1}";
    private const string FRAGMENT_DUMP = "shaders/fs_{0:D4}.frag";
    private const string FRAGMENT_HEADER = "// {0}\n// frame {1}\n{2}";
    private const string FAILED_VERTEX = "shaders/{0:X16}.vert";
    private const string FAILED_FRAGMENT = "shaders/{0:X16}.frag";
    private const string LINK_ERROR = "shader {0:X16} failed: {1}{2}";

    private static ulong _Hash(ReadOnlySpan<uint> s, ulong h = FNV_SEED)
    {
        var hash = new WordHash(s, h);
        PixelTraversal.Apply(ref hash, FIRST, s.Length);
        return hash.Value;
    }

    private static ulong _lastVsKey;
    private static readonly int PROBE_X = int.TryParse(Environment.GetEnvironmentVariable("BOOM_PROBE_X"), out var px) ? px : -1, PROBE_Y = int.TryParse(Environment.GetEnvironmentVariable("BOOM_PROBE_Y"), out var py) ? py : -1;
    private static readonly ulong SKIP_VS = ulong.TryParse(Environment.GetEnvironmentVariable("BOOM_SKIP_VS"), System.Globalization.NumberStyles.HexNumber, null, out var sv) ? sv : 0;
    private static readonly bool DUMP_SHADERS = Environment.GetEnvironmentVariable("BOOM_SHADER_DUMP") == "1";

    private static uint _Program()
    {
        if (_codeDirty) { _codeHash = _Hash(CODE); _codeHash = _Hash(SWIZZLE, _codeHash); _codeDirty = false; }

        var entry = (int)Mask(REGS[ENTRY_POINT], HALF_MASK);
        var outputs = _Outputs();
        var vsKey = Xor(Xor(_codeHash, (ulong)entry * ENTRY_MIX), _Hash(MemoryMarshal.Cast<byte, uint>(outputs)) * OUTPUT_MIX);
        _lastVsKey = vsKey;
        var fsKey = PicaFragment.Capture(REGS);
        if (PROGRAMS.TryGetValue((vsKey, fsKey), out var program)) return program;

        if (!VS_SOURCES.TryGetValue(vsKey, out var vsSource))
        {
            VS_SOURCES[vsKey] = vsSource = PicaShader.Translate(CODE, SWIZZLE, entry, outputs);
            if (DUMP_SHADERS)
            {
                Directory.CreateDirectory(SHADER_DIRECTORY);
                File.WriteAllText(string.Format(VERTEX_DUMP, vsKey), string.Format(VERTEX_HEADER, Frame, vsSource));
            }
        }

        var fsSource = PicaFragment.Generate(REGS);
        if (DUMP_SHADERS)
        {
            Directory.CreateDirectory(SHADER_DIRECTORY);
            File.WriteAllText(string.Format(FRAGMENT_DUMP, PROGRAMS.Count), string.Format(FRAGMENT_HEADER, PicaFragment.Key(REGS), Frame, fsSource));
        }

        var vs = Gl.Compile(Gl.VERTEX_SHADER, vsSource, out var log1);
        var fs = Gl.Compile(Gl.FRAGMENT_SHADER, fsSource, out var log2);
        program = vs != 0 && fs != 0 ? Gl.Link(vs, fs, out var log3) : UNLINKED;
        if (program == 0)
        {
            Directory.CreateDirectory(SHADER_DIRECTORY);
            File.WriteAllText(string.Format(FAILED_VERTEX, vsKey), vsSource);
            File.WriteAllText(string.Format(FAILED_FRAGMENT, vsKey), fsSource);
            Warn(string.Format(LINK_ERROR, vsKey, log1, log2));
        }

        PROGRAMS[(vsKey, fsKey)] = program;
        return program;
    }

    private static readonly byte[] OUTPUTS = new byte[OUTPUT_SLOTS];

    private static byte[] _Outputs()
    {
        Array.Fill(OUTPUTS, (byte)SEMANTIC_MASK);
        var mask = Mask(REGS[OUTPUT_MASK], HALF_MASK);
        var map = new OutputMap(OUTPUTS, mask);
        PixelTraversal.Apply(ref map, FIRST, REGISTER_COUNT);

        return OUTPUTS;
    }

    private static readonly float[] VS_DATA = new float[(96 + 4 + 1 + 1) * 4];
    private static readonly float[] FS_DATA = new float[(6 + 3) * 4];

    private static bool _HudProjection()
    {
        var depth = FLOAT_UNIFORMS[Z * VEC_SIZE + Z];
        var divisor = FLOAT_UNIFORMS[W * VEC_SIZE + Z];
        return divisor == ZERO_BIAS
            ? MathF.Abs(depth - ORTHO_DEPTH) < HUD_EPSILON
            : MathF.Abs(depth / divisor + HUD_DEPTH) < HUD_EPSILON;
    }

    private static float _HudShift(int vertexCount)
    {
        if (!ScreenComposition.FillStage || !_HudProjection()) return ZERO_BIAS;

        var shift = ScreenComposition.HudOffset;
        if (shift == ZERO_BIAS || FLOAT_UNIFORMS[W * VEC_SIZE + Z] != ZERO_BIAS) return shift;

        return ScreenComposition.CenteredCaption(FLOAT_UNIFORMS, _vertexData, VERTEX_STRIDE, vertexCount)
            ? ZERO_BIAS : shift;
    }

    private static void _UploadUniforms(int vertexCount)
    {
        FLOAT_UNIFORMS.CopyTo(VS_DATA, FIRST);
        var upper = ScreenComposition.Widen && _F24(VIEWPORT_X) == SCREEN_HALF_WIDTH && _F24(VIEWPORT_Y) == SCREEN_HALF_HEIGHT;
        VS_DATA[ASPECT_OFFSET * VEC_SIZE] = upper ? ScreenComposition.Projection : DEFAULT_ASPECT;
        VS_DATA[ASPECT_OFFSET * VEC_SIZE + Y] = upper ? _HudShift(vertexCount) : ZERO_BIAS;
        _UploadIntegers(X);
        _UploadIntegers(Y);
        _UploadIntegers(Z);
        _UploadIntegers(W);
        MemoryMarshal.Cast<float, uint>(VS_DATA.AsSpan(BOOL_OFFSET * VEC_SIZE, VEC_SIZE))[0] = Mask(REGS[BOOL_REGISTER], HALF_MASK);
        fixed (float* p = VS_DATA) Gl.NamedBufferSubData(_vsUbo, START_OFFSET, VS_DATA.Length * FLOAT_BYTES, p);
        Gl.BindBufferBase(Gl.UNIFORM_BUFFER, VS_BINDING, _vsUbo);

        Array.ForEach(COMBINERS, static s => _Color(REGS[PicaFragment.STAGE_BASE[s] + STAGE_COLOR], FS_DATA.AsSpan(s * VEC_SIZE, VEC_SIZE)));
        _Color(REGS[COMBINER_BUFFER], FS_DATA.AsSpan(BUFFER_OFFSET, VEC_SIZE));
        var scale = _F24(DEPTH_SCALE);
        var offset = _F24(DEPTH_OFFSET);
        FS_DATA[ALPHA_OFFSET] = Extract(REGS[ALPHA_TEST], BYTE_BITS, BYTE_MASK);
        FS_DATA[SCALE_SLOT] = scale;
        FS_DATA[BIAS_SLOT] = offset;
        var depth = scale == -DEPTH_UNIT && offset == ZERO_BIAS ? DEPTH_NATIVE : DEPTH_CUSTOM;
        FS_DATA[DEPTH_SLOT] = !HasAny(REGS[DEPTH_MODE], FLAG) ? W_BUFFER : depth;
        FS_DATA[TEX_SCALE_S0] = FS_DATA[TEX_SCALE_T0] = FS_DATA[TEX_SCALE_S1] = FS_DATA[TEX_SCALE_T1] = UNIT_SCALE;
        fixed (float* p = FS_DATA) Gl.NamedBufferSubData(_fsUbo, START_OFFSET, FS_DATA.Length * FLOAT_BYTES, p);
        Gl.BindBufferBase(Gl.UNIFORM_BUFFER, FS_BINDING, _fsUbo);
        if (!PicaLighting.Enabled(REGS)) return;

        PicaLighting.Fill(REGS);
        fixed (float* p = PicaLighting.DATA) Gl.NamedBufferSubData(_lightUbo, START_OFFSET, PicaLighting.DATA.Length * FLOAT_BYTES, p);
        Gl.BindBufferBase(Gl.UNIFORM_BUFFER, LIGHT_BINDING, _lightUbo);
        if (PicaLighting.LutDirty)
        {
            fixed (float* p = PicaLighting.LUT) Gl.TextureSubImage2D(_lutTex, BASE_LEVEL, ORIGIN, ORIGIN, LUT_WIDTH, LUT_HEIGHT, Gl.RG, Gl.FLOAT, p);
            PicaLighting.LutDirty = false;
        }

        Gl.BindTextureUnit(LUT_UNIT, _lutTex);
    }

    private static void _Color(uint rgba, Span<float> d)
    {
        d[0] = Mask(rgba, BYTE_MASK) / CHANNEL_MAX;
        d[Y] = Extract(rgba, BYTE_BITS, BYTE_MASK) / CHANNEL_MAX;
        d[Z] = Extract(rgba, HALF_BITS, BYTE_MASK) / CHANNEL_MAX;
        d[W] = ShiftRight(rgba, PACKED_BITS) / CHANNEL_MAX;
    }

    private static readonly int[] COMBINERS = [0, 1, 2, 3, 4, 5];

    private static void _UploadIntegers(int i)
    {
        var ints = MemoryMarshal.Cast<float, int>(VS_DATA.AsSpan(FLOAT_VECTORS * VEC_SIZE, INT_SLOTS));
        var r = REGS[INT_BASE + i];
        ints[i * VEC_SIZE] = (int)Mask(r, BYTE_MASK);
        ints[i * VEC_SIZE + 1] = (int)Extract(r, BYTE_BITS, BYTE_MASK);
        ints[i * VEC_SIZE + Z] = (int)Extract(r, HALF_BITS, BYTE_MASK);
        ints[i * VEC_SIZE + W] = (int)Extract(r, PACKED_BITS, BYTE_MASK);
    }
}
