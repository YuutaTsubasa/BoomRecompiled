using static BitHelper;
using System.Runtime.InteropServices;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private const int TEXTURE_CONFIG = 0x80, CUBE_UNIT = 3, UNIT_A = 0, UNIT_B = 1, UNIT_C = 2;
    private const int TYPE_SHIFT = 28, DISABLED_TYPE = 5, CUBE_TYPE = 1, SHADOW_CUBE_TYPE = 4;
    private const int TEXTURE_LIMIT = 1024, MAX_TEX_DUMPS = 400, RGB_BYTES = 3, RGBA_BYTES = 4, BLUE = 2;
    private const int SAMPLER_KEY = 0x0100_7706, BORDER_MODE = 1, BORDER_ALT = 5, REPEAT_MODE = 2;
    private const int REPEAT_ALT = 6, REPEAT_RESERVED = 7, MIRROR_MODE = 3, MAG_SHIFT = 1, MIN_SHIFT = 2;
    private const int WRAP_S_SHIFT = 12, WRAP_T_SHIFT = 8, WRAP_MASK = 7, TARGET_SIZE = 0x11E;
    private const int DIMENSION_MASK = 0x7FF, HEIGHT_SHIFT = 12, MIN_HEIGHT = 1, LCD_HEIGHT = 240;
    private const int LCD_WIDTH = 400, OFFSCREEN_TALL = 1024, OFFSCREEN_WIDTH = 256, OFFSCREEN_HALF = 512;
    private const int COLOR_FORMAT = 0x117, TYPE_MASK = 7;

    private const string UNSUPPORTED_TEXTURE = "cube/shadow textures are not supported yet";
    private const string TEXTURE_INFO = "[tex] new 0x{0:X8} (va 0x{1:X8}) {2}x{3} format {4}";
    private const string TEXTURE_PATH = "tex";
    private const string TEXTURE_DUMP = "tex/{0:X8}_{1}x{2}_f{3}.ppm";
    private const string RGB_HEADER = "P6 {0} {1} 255\n";

    private static readonly Dictionary<(uint, uint, int, int), Texture> TEXTURES = new();
    private static readonly Dictionary<(uint, uint), uint> SAMPLERS = new();
    private static byte[] _decode = new byte[TEXTURE_LIMIT * TEXTURE_LIMIT * RGBA_BYTES];

    private static readonly (uint Border, uint Dims, uint Param, uint Address, uint Format)[] UNITS =
    [
        (0x81, 0x82, 0x83, 0x85, 0x8E), (0x91, 0x92, 0x93, 0x95, 0x96), (0x99, 0x9A, 0x9B, 0x9D, 0x9E),
    ];

    private static void _BindTextures()
    {
        var config = REGS[TEXTURE_CONFIG];
        Gl.BindTextureUnit(CUBE_UNIT, _emptyCube);
        _BindTexture(UNIT_A, config);
        _BindTexture(UNIT_B, config);
        _BindTexture(UNIT_C, config);
    }

    private static void _BindTexture(int u, uint config)
    {
        var t = UNITS[u];
        var type = Extract(REGS[t.Param], TYPE_SHIFT, TYPE_MASK);
        if (Extract(config, u, FLAG) == 0 || (u == 0 && type is CUBE_TYPE or SHADOW_CUBE_TYPE or DISABLED_TYPE))
        {
            if (u == 0 && type is CUBE_TYPE or SHADOW_CUBE_TYPE) Warn(UNSUPPORTED_TEXTURE);
            Gl.BindTextureUnit((uint)u, _emptyTex);
            return;
        }

        var w = (int)Extract(REGS[t.Dims], HALF_BITS, DIMENSION_MASK);
        var h = (int)Mask(REGS[t.Dims], DIMENSION_MASK);
        var pa = Mask(REGS[t.Address], ADDRESS_MASK) * ADDRESS_UNIT;
        var format = Mask(REGS[t.Format], NIBBLE);
        var texture = _TextureFor(pa, format, w, h);
        Gl.BindTextureUnit((uint)u, texture);
        _ReplayTexture(u, texture, w, h);
        Gl.BindSampler((uint)u, _Sampler(REGS[t.Param], REGS[t.Border]));
    }

    static partial void _ReplayTexture(int unit, uint texture, int width, int height);

    private static int _texDumps;
    private static readonly bool TEX_LOG = Environment.GetEnvironmentVariable("BOOM_TEX_LOG") == "1";

    private static uint _TextureFor(uint pa, uint format, int w, int h)
    {
        if (w == 0 || h == 0 || w > TEXTURE_LIMIT || h > TEXTURE_LIMIT) return _emptyTex;

        Surfaces.Flush(pa, (uint)PicaTexture.Size(format, w, h));
        var key = (pa, format, w, h);
        if (!TEXTURES.TryGetValue(key, out var tex))
        {
            uint id;
            Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &id);
            Gl.TextureStorage2D(id, LEVELS, Gl.RGBA8, w, h);
            TEXTURES[key] = tex = new Texture { Gl = id };
            if (TEX_LOG) Runtime.Log(string.Format(TEXTURE_INFO, pa, ToVirtual(pa), w, h, format));
        }

        if (tex.Checked == Frame) return tex.Gl;

        tex.Checked = Frame;
        var va = ToVirtual(pa);
        var size = PicaTexture.Size(format, w, h);
        if (M.Region(va).Size == 0) return _emptyTex;

        var src = M.Span(va, size);
        var buttons = FaceButtonAtlas.Current;
        var unchanged = src.SequenceEqual(tex.Snapshot);
        if (unchanged && (tex.Buttons == null || tex.Buttons == buttons)) return tex.Gl;

        var first = tex.Snapshot.Length == 0;
        if (!unchanged) tex.Snapshot = src.ToArray();
        if (_decode.Length < w * h * RGBA_BYTES) _decode = new byte[w * h * RGBA_BYTES];
        PicaTexture.Decode(tex.Snapshot, format, w, h, _decode);
        if (TEX_LOG && first && _texDumps++ < MAX_TEX_DUMPS)
        {
            var ppm = new byte[w * h * RGB_BYTES];
            Array.ForEach(Enumerable.Range(0, w * h).ToArray(), i => { var gl = (h - 1 - i / w) * w + i % w; ppm[i * RGB_BYTES] = _decode[gl * RGBA_BYTES]; ppm[i * RGB_BYTES + 1] = _decode[gl * RGBA_BYTES + 1]; ppm[i * RGB_BYTES + BLUE] = _decode[gl * RGBA_BYTES + BLUE]; });

            Directory.CreateDirectory(TEXTURE_PATH);
            File.WriteAllBytes(string.Format(TEXTURE_DUMP, pa, w, h, format), [.. System.Text.Encoding.ASCII.GetBytes(string.Format(RGB_HEADER, w, h)), .. ppm]);
        }

        _ApplyPrompts(tex, buttons, unchanged, format, w, h);
        fixed (byte* p = _decode) Gl.TextureSubImage2D(tex.Gl, BASE_LEVEL, ORIGIN, ORIGIN, w, h, Gl.RGBA, Gl.UNSIGNED_BYTE, p);
        return tex.Gl;
    }

    private static void _ApplyPrompts(Texture tex, FaceButtonAtlas buttons, bool unchanged, uint format, int w, int h)
    {
        if (!unchanged)
        {
            tex.Buttons = FaceButtonAtlas.Candidate(format, w, h)
                && FaceButtonAtlas.Known(_Hash(MemoryMarshal.Cast<byte, uint>(_decode).Slice(FIRST, w * h))) ? buttons : null;
        }

        if (tex.Buttons == null) return;

        tex.Buttons = buttons;
        buttons.Apply(MemoryMarshal.Cast<byte, uint>(_decode));
    }

    private static uint _Sampler(uint param, uint border)
    {
        var key = (Mask(param, SAMPLER_KEY), border);
        if (SAMPLERS.TryGetValue(key, out var s)) return s;

        Gl.CreateSamplers(GL_COUNT, &s);
        static int Wrap(uint m) => (int)(m switch { BORDER_MODE or BORDER_ALT => Gl.CLAMP_TO_BORDER, REPEAT_MODE or REPEAT_ALT or REPEAT_RESERVED => Gl.REPEAT, MIRROR_MODE => Gl.MIRRORED_REPEAT, _ => Gl.CLAMP_TO_EDGE });
        Gl.SamplerParameteri(s, Gl.TEXTURE_MAG_FILTER, (int)(Extract(param, MAG_SHIFT, FLAG) != 0 ? Gl.LINEAR : Gl.NEAREST));
        Gl.SamplerParameteri(s, Gl.TEXTURE_MIN_FILTER, (int)(Extract(param, MIN_SHIFT, FLAG) != 0 ? Gl.LINEAR : Gl.NEAREST));
        Gl.SamplerParameteri(s, Gl.TEXTURE_WRAP_S, Wrap(Extract(param, WRAP_S_SHIFT, WRAP_MASK)));
        Gl.SamplerParameteri(s, Gl.TEXTURE_WRAP_T, Wrap(Extract(param, WRAP_T_SHIFT, WRAP_MASK)));
        var c = stackalloc float[VEC_SIZE];
        c[0] = Mask(border, BYTE_MASK) / CHANNEL_MAX; c[Y] = Extract(border, BYTE_BITS, BYTE_MASK) / CHANNEL_MAX; c[Z] = Extract(border, HALF_BITS, BYTE_MASK) / CHANNEL_MAX; c[W] = ShiftRight(border, PACKED_BITS) / CHANNEL_MAX;
        Gl.SamplerParameterfv(s, Gl.TEXTURE_BORDER_COLOR, c);
        SAMPLERS[key] = s;
        return s;
    }

    private static uint _BindTargets(out int width, out int height)
    {
        var dims = REGS[TARGET_SIZE];
        width = (int)Mask(dims, DIMENSION_MASK);
        height = (int)Extract(dims, HEIGHT_SHIFT, COORD_MASK) + 1;
        var colorAddr = Mask(REGS[COLOR_ADDRESS], ADDRESS_MASK) * ADDRESS_UNIT;
        var depthAddr = Mask(REGS[DEPTH_ADDRESS], ADDRESS_MASK) * ADDRESS_UNIT;
        if (width == 0 || height <= MIN_HEIGHT) { width = height = EMPTY_SIZE; return uint.MaxValue; }

        int scale = ScreenComposition.HighResolution && (width, height) is (LCD_HEIGHT, LCD_WIDTH) or (OFFSCREEN_WIDTH, OFFSCREEN_TALL) or (OFFSCREEN_WIDTH, OFFSCREEN_HALF)
            ? ScreenComposition.RESOLUTION : NATIVE_SCALE;
        var color = colorAddr != 0 ? Surfaces.Get(colorAddr, width, height, Extract(REGS[COLOR_FORMAT], HALF_BITS, TYPE_MASK), false, scale) : null;
        var depthEnabled = depthAddr != 0 && (REGS[DEPTH_READ] != 0 || REGS[DEPTH_WRITE] != 0);
        var depth = depthEnabled ? Surfaces.Get(depthAddr, width, height, Mask(REGS[DEPTH_FORMAT], PAIR_MASK), true, scale) : null;
        Surfaces.Current = color;
        Surfaces.CurrentDepth = depth;
        return Surfaces.Bind(color, depth);
    }
}
