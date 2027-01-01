using static BitHelper;
using System.Text;

namespace Boom.Ctr.Gpu;

public static partial class PicaLighting
{
    public readonly record struct Signature(uint LastSlot, uint ConfigA, uint ConfigB, uint Absolute,
        uint Input, uint Factor, uint Permutation, uint Flags);

    private struct LightFlags(uint[] registers) : IPixelVisitor
    {
        public uint Value;

        public void Visit(int slot)
        {
            var shift = slot * SLOT_BITS;
            var light = Extract(registers[PERMUTATION], shift, LIGHT_MASK);
            var flags = Mask(registers[FLAG_BASE + light * LIGHT_STRIDE], CONFIG_MASK);
            Value = Combine(Value, ShiftLeft(flags, shift));
        }
    }

    private readonly struct LightUpload(uint[] r) : IPixelVisitor
    {
        public void Visit(int n)
        {
            var d = DATA.AsSpan();
            var b = LIGHT_BASE + (uint)n * LIGHT_STRIDE;
            var l = d.Slice(n * LIGHT_VECTORS * COMPONENTS, LIGHT_VECTORS * COMPONENTS);
            _Color(r[b], l[..COMPONENTS]);
            _Color(r[b + 1], l.Slice(SECOND_SPECULAR_OFFSET, COMPONENTS));
            _Color(r[b + DIFFUSE_REG], l.Slice(DIFFUSE_OFFSET, COMPONENTS));
            _Color(r[b + AMBIENT_REG], l.Slice(AMBIENT_OFFSET, COMPONENTS));
            l[POS_X] = _F16(r[b + POS_REG]); l[POS_Y] = _F16(ShiftRight(r[b + POS_REG], HALF_BITS)); l[POS_Z] = _F16(r[b + POS_Z_REG]); l[POS_W] = PADDING;
            l[SPOT_X] = _S13(r[b + SPOT_REG]); l[SPOT_Y] = _S13(ShiftRight(r[b + SPOT_REG], HALF_BITS)); l[SPOT_Z] = _S13(r[b + SPOT_Z_REG]); l[SPOT_W] = PADDING;
            l[DISTANCE_BIAS] = _F20(r[b + BIAS_REG]); l[DISTANCE_SCALE] = _F20(r[b + SCALE_REG]); l[DISTANCE_Z] = l[DISTANCE_W] = PADDING;
        }
    }

    private const uint LIGHT_BASE = 0x140u;
    private const int SECOND_SPECULAR_OFFSET = 4, DIFFUSE_REG = 2, DIFFUSE_OFFSET = 8, AMBIENT_REG = 3;
    private const int AMBIENT_OFFSET = 12, POS_X = 16, POS_Y = 17, POS_REG = 4, POS_Z = 18, POS_Z_REG = 5;
    private const int POS_W = 19, SPOT_X = 20, SPOT_Y = 21, SPOT_REG = 6, HALF_BITS = 16, SPOT_Z = 22;
    private const int SPOT_Z_REG = 7, SPOT_W = 23, DISTANCE_BIAS = 24, BIAS_REG = 0xA, DISTANCE_SCALE = 25;
    private const int SCALE_REG = 0xB, DISTANCE_Z = 26, DISTANCE_W = 27, DISABLE_REG = 0x1C6, TABLE_SHIFT = 8;
    private const int TABLE_MASK = 0x1F, TABLES = 24, ENTRIES = 256, PAIR = 2, VALUE_MASK = 0xFFF;
    private const int SIGN_EXTEND = 8, SIGN_SHIFT = 20;
    private const float VALUE_SCALE = 4095f;
    private const int LUT_REG = 0x1C5;
    private const uint INDEX_BITS = 0xFFu;
    private const int INDEX_MASK = 0xFF, HALF_MASK = 0xFFFF, HALF_SHIFT = 10, HALF_EXP = 0x1F;
    private const int HALF_MANTISSA = 0x3FF;
    private const float HALF_STEPS = 1024f;
    private const int HALF_BIAS = 15, HALF_SIGN = 0x8000, FLOAT20_MASK = 0xFFFFF, FLOAT20_SHIFT = 12;
    private const int FLOAT20_EXP = 0x7F, NO_VALUE = 0, FLOAT20_MANTISSA = 0xFFF;
    private const float FLOAT20_STEPS = 4096f;
    private const int IMPLICIT_BIT = 1, RADIX = 2, FLOAT20_BIAS = 63, FLOAT20_SIGN = 0x80000, RED_SHIFT = 20;
    private const int GREEN_SLOT = 1, GREEN_SHIFT = 10, BLUE_SLOT = 2, COLOR_MASK = 0x3FF;
    private const float CHANNEL_MAX = 255f;
    private const int ALPHA_SLOT = 3, PADDING = 0, DIRECTION_SHIFT = 19;
    private const float DIRECTION_SCALE = 2047f;
    private const int FIRST = 0, AMBIENT_INDEX = 0x1C0, LIGHT_COUNT = 8, COMPONENTS = 4;
    private const int PROFILE_DUAL_SPOT = 6, PROFILE_DUAL = 2, PROFILE_FRESNEL = 1, PROFILE_DUAL_FRESNEL = 3;
    private const int PROFILE_REFLECT = 4, PROFILE_REFLECT_FRESNEL = 5, SCALE_DOUBLE = 1, SCALE_QUAD = 2;
    private const int SCALE_OCTUPLE = 3, SCALE_QUARTER = 6, SCALE_HALF = 7, CONFIG_A = 0x1C3;
    private const int CONFIG_B = 0x1C4, PROFILE_SHIFT = 4, CONFIG_MASK = 0xF, BUMP_MODE = 28, BUMP_UNIT = 22;
    private const int BUMP_MASK = 3, NORMAL_BUMP = 1, NO_RECONSTRUCT = 30, TANGENT_BUMP = 2, LAST_TEXTURE = 2;
    private const int COUNT_REG = 0x1C2, LUT_INPUT = 0x1D1, LUT_ABSOLUTE = 0x1D0, VIEW_HALF = 1;
    private const int NORMAL_VIEW = 2, LIGHT_NORMAL = 3, LIGHT_SPOT = 4, SPOT_VECTOR = 5, TANGENT_HALF = 5;
    private const int PROFILE_FULL = 8, LUT_FACTOR = 0x1D2, INPUT_MASK = 7, PERMUTATION = 0x1D9;
    private const int SLOT_BITS = 4, LIGHT_MASK = 7, FLAG_BASE = 0x149, LIGHT_STRIDE = 0x10;
    private const int DIRECTIONAL_BIT = 1, SIDED_BIT = 2, LIGHT_VECTORS = 7, CLAMP_BIT = 27, SPOT_BASE = 8;
    private const int DISTANCE_BIT = 24, FLAG = 1, DISTANCE_BASE = 16, POS_VECTOR = 4, DISTANCE_VECTOR = 6;
    private const int DIFFUSE_VECTOR = 2, AMBIENT_VECTOR = 3, DISABLE_D0 = 16, GEO_A = 4, DISABLE_RR = 20;
    private const int DISABLE_RG = 21, DISABLE_RB = 22, DISABLE_D1 = 17, GEO_B = 8, FRESNEL_SHIFT = 2;
    private const int FRESNEL_MASK = 3, DISABLE_FR = 19, DIFFUSE_MASK = 1, SPECULAR_MASK = 2;

    public static readonly float[] LUT = new float[24 * 256 * 2];
    public static bool LutDirty = true;

    public static readonly float[] DATA = new float[(8 * 7 + 1) * 4];

    public static bool Enabled(uint[] r) => !HasAny(r[DISABLE_REG], FLAG);

    public static void WriteLut(uint[] regs, uint value)
    {
        var config = regs[LUT_REG];
        var index = (int)Mask(config, INDEX_MASK);
        var table = (int)Extract(config, TABLE_SHIFT, TABLE_MASK);
        if (table < TABLES)
        {
            var o = (table * ENTRIES + index) * PAIR;
            LUT[o] = Mask(value, VALUE_MASK) / VALUE_SCALE;
            LUT[o + 1] = ShiftRight((int)ShiftLeft(value, SIGN_EXTEND), SIGN_SHIFT) / VALUE_SCALE;
            LutDirty = true;
        }

        regs[LUT_REG] = Combine(Without(config, INDEX_BITS), (uint)Mask(index + 1, INDEX_MASK));
    }

    private static float _F16(uint v)
    {
        v = Mask(v, HALF_MASK);
        var e = (int)Extract(v, HALF_SHIFT, HALF_EXP);
        if (e == 0) return NO_VALUE;

        var m = Mask(v, HALF_MANTISSA) / HALF_STEPS;
        var f = (IMPLICIT_BIT + m) * MathF.Pow(RADIX, e - HALF_BIAS);
        return HasAny(v, HALF_SIGN) ? -f : f;
    }

    private static float _F20(uint v)
    {
        v = Mask(v, FLOAT20_MASK);
        var e = (int)Extract(v, FLOAT20_SHIFT, FLOAT20_EXP);
        if (e == 0) return NO_VALUE;

        var m = Mask(v, FLOAT20_MANTISSA) / FLOAT20_STEPS;
        var f = (IMPLICIT_BIT + m) * MathF.Pow(RADIX, e - FLOAT20_BIAS);
        return HasAny(v, FLOAT20_SIGN) ? -f : f;
    }

    private static void _Color(uint c, Span<float> d)
    {
        d[0] = Extract(c, RED_SHIFT, COLOR_MASK) / CHANNEL_MAX;
        d[GREEN_SLOT] = Extract(c, GREEN_SHIFT, COLOR_MASK) / CHANNEL_MAX;
        d[BLUE_SLOT] = Mask(c, COLOR_MASK) / CHANNEL_MAX;
        d[ALPHA_SLOT] = PADDING;
    }

    private static float _S13(uint v) => ShiftRight((int)ShiftLeft(v, DIRECTION_SHIFT), DIRECTION_SHIFT) / DIRECTION_SCALE;

    public static void Fill(uint[] r)
    {
        var lights = new LightUpload(r);
        PixelTraversal.Apply(ref lights, FIRST, LIGHT_COUNT);
        _Color(r[AMBIENT_INDEX], DATA.AsSpan(LIGHT_COUNT * LIGHT_VECTORS * COMPONENTS, COMPONENTS));
    }

    internal static Signature? Capture(uint[] r)
    {
        if (!Enabled(r)) return null;

        var last = Mask(r[COUNT_REG], LIGHT_MASK);
        var flags = new LightFlags(r);
        PixelTraversal.Apply(ref flags, FIRST, (int)last + 1);
        return new(last, r[CONFIG_A], r[CONFIG_B], r[LUT_ABSOLUTE], r[LUT_INPUT], r[LUT_FACTOR], r[PERMUTATION], flags.Value);
    }

    public static string Key(uint[] r)
    {
        if (!Enabled(r)) return DISABLED;

        var sb = new StringBuilder();
        sb.Append(string.Format(LIGHT_KEY, Mask(r[COUNT_REG], LIGHT_MASK), r[CONFIG_A], r[CONFIG_B], r[LUT_ABSOLUTE], r[LUT_INPUT], r[LUT_FACTOR], r[PERMUTATION]));
        Array.ForEach(LIGHTS, i =>
        {
            if (i > (int)Mask(r[COUNT_REG], LIGHT_MASK)) return;

            sb.Append(SEPARATOR).Append(Mask(r[FLAG_BASE + Extract(r[PERMUTATION], i * SLOT_BITS, LIGHT_MASK) * LIGHT_STRIDE], CONFIG_MASK));
        });
        return sb.ToString();
    }

    public const string DECLARATIONS = """
        layout(std140, binding = 3) uniform Lights { vec4 light[8 * 7]; vec4 globalAmbient; };
        BOOM_SAMPLER(4) uniform sampler2D lightLut;
        float LutAt(int t, int i, float d) { vec2 e = texelFetch(lightLut, ivec2(i, t), 0).rg; return e.r + e.g * d; }
        float LutU(int t, float p) { int i = int(clamp(floor(p * 256.0), 0.0, 255.0)); return LutAt(t, i, p * 256.0 - float(i)); }
        float LutS(int t, float p) { int i = int(clamp(floor(p * 128.0), -128.0, 127.0)); float d = p * 128.0 - float(i); if (i < 0) i += 256; return LutAt(t, i, d); }
        vec3 QRotate(vec4 q, vec3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

        """;

    private const int D0 = 0, D1 = 1, SP = 2, FR = 3, RB = 4, RG = 5, RR = 6;

    private static bool _Supported(uint config, int sampler) => sampler switch
    {
        D0 => config != PROFILE_FRESNEL,
        D1 => config is PROFILE_DUAL or PROFILE_DUAL_FRESNEL or PROFILE_DUAL_SPOT or PROFILE_FULL,
        SP => config is not (PROFILE_DUAL or PROFILE_DUAL_FRESNEL),
        FR => config is PROFILE_FRESNEL or PROFILE_DUAL_FRESNEL or PROFILE_REFLECT_FRESNEL or PROFILE_FULL,
        RB or RG => config is PROFILE_REFLECT or PROFILE_REFLECT_FRESNEL or PROFILE_FULL,
        _ => true,
    };

    private static string _Scale(uint code) => code switch { 0 => UNIT, SCALE_DOUBLE => DOUBLE, SCALE_QUAD => QUAD, SCALE_OCTUPLE => OCTUPLE, SCALE_QUARTER => QUARTER, SCALE_HALF => HALF, _ => UNIT };

    public static string Generate(uint[] r)
    {
        var sb = new StringBuilder();
        var config0 = r[CONFIG_A];
        var config1 = r[CONFIG_B];
        var config = Extract(config0, PROFILE_SHIFT, CONFIG_MASK);
        var bumpMode = Extract(config0, BUMP_MODE, BUMP_MASK);
        var bumpUnit = Extract(config0, BUMP_UNIT, BUMP_MASK);
        sb.Append(INIT_SUM);
        sb.Append(INIT_NORMAL);
        if (bumpMode == NORMAL_BUMP)
        {
            sb.Append(string.Format(NORMAL_MAP, Math.Min(bumpUnit, LAST_TEXTURE)));
            if (Extract(config0, NO_RECONSTRUCT, FLAG) == 0) sb.Append(RECONSTRUCT_Z);
        }
        else if (bumpMode == TANGENT_BUMP) sb.Append(string.Format(TANGENT_MAP, Math.Min(bumpUnit, LAST_TEXTURE)));
        sb.Append(ROTATE);
        sb.Append(VIEW);

        var count = (int)Mask(r[COUNT_REG], LIGHT_MASK) + 1;
        Array.ForEach(LIGHTS, i =>
        {
            if (i >= count) return;

            _EmitLight(sb, r, config0, config1, config, i);
        });

        sb.Append(AMBIENT);
        sb.Append(COMMIT);
        return sb.ToString();
    }

    private static readonly int[] LIGHTS = [0, 1, 2, 3, 4, 5, 6, 7];

    private static string _Index(uint[] r, uint config, int sampler, int n, bool twoSided)
    {
        var bit = sampler * SLOT_BITS;
        var input = Extract(r[LUT_INPUT], bit, INPUT_MASK);
        var abs = Extract(r[LUT_ABSOLUTE], bit + 1, FLAG) == 0;
        var dot = input switch
        {
            0 => DOT_NH,
            VIEW_HALF => DOT_VH,
            NORMAL_VIEW => DOT_NV,
            LIGHT_NORMAL => DOT_LN,
            LIGHT_SPOT => string.Format(DOT_SPOT, n * LIGHT_VECTORS + SPOT_VECTOR),
            TANGENT_HALF => config == PROFILE_FULL ? DOT_TANGENT : NEUTRAL,
            _ => NEUTRAL,
        };
        return abs ? string.Format(LUT_UNSIGNED, (twoSided ? string.Format(ABSOLUTE, dot) : string.Format(SATURATE, dot))) : string.Format(LUT_SIGNED, dot);
    }

    private static void _EmitLight(StringBuilder sb, uint[] r, uint config0, uint config1, uint config, int i)
    {
        string Lookup(int sampler, int table, int n, bool twoSided) =>
            string.Format(LUT_SCALE, _Scale(Extract(r[LUT_FACTOR], sampler * SLOT_BITS, INPUT_MASK)), string.Format(_Index(r, config, sampler, n, twoSided), table));

        bool Uses(int sampler, int disableBit) => _Supported(config, sampler) && Extract(config1, disableBit, FLAG) == 0;
        var n = (int)Extract(r[PERMUTATION], i * SLOT_BITS, LIGHT_MASK);
        var flags = r[FLAG_BASE + n * LIGHT_STRIDE];
        var directional = HasAny(flags, DIRECTIONAL_BIT);
        var twoSided = HasAny(flags, SIDED_BIT);
        var b = n * LIGHT_VECTORS;
        sb.Append(string.Format(LIGHT_BEGIN, n));
        sb.Append(directional ? string.Format(DIRECTIONAL, b + POS_VECTOR) : string.Format(POSITIONAL, b + POS_VECTOR));
        sb.Append(HALF_VECTOR);
        sb.Append(twoSided ? TWO_SIDED : FRONT_ONLY);
        if (Extract(config0, CLAMP_BIT, FLAG) != 0) sb.Append(SPECULAR_CLAMP);
        sb.Append(GEOMETRIC);
        var spot = _Supported(config, SP) && Extract(config1, SPOT_BASE + n, FLAG) == 0 ? Lookup(SP, SPOT_BASE + n, n, twoSided) : UNIT;
        sb.Append(string.Format(SPOT_ATTENUATION, spot));
        sb.Append(Extract(config1, DISTANCE_BIT + n, FLAG) == 0
            ? string.Format(DISTANCE_ATTENUATION, DISTANCE_BASE + n, b + DISTANCE_VECTOR, b + POS_VECTOR, b + DISTANCE_VECTOR)
            : NO_ATTENUATION);
        _EmitSpecular(sb, flags, b, n, twoSided, Lookup, Uses);
        _EmitFresnel(sb, config0, n, twoSided, Lookup, Uses);
        sb.Append(string.Format(DIFFUSE_SUM, b + DIFFUSE_VECTOR, b + AMBIENT_VECTOR));
        sb.Append(SPECULAR_SUM);
        sb.Append(END_LIGHT);
    }

    private static void _EmitSpecular(StringBuilder sb, uint flags, int b, int n, bool twoSided,
        Func<int, int, int, bool, string> Lookup, Func<int, int, bool> Uses)
    {
        sb.Append(string.Format(DISTRIBUTION_A, (Uses(D0, DISABLE_D0) ? Lookup(D0, D0, n, twoSided) : UNIT)));
        sb.Append(string.Format(FIRST_SPECULAR, b, (HasAny(flags, GEO_A) ? APPLY_GEOMETRY : NO_GEOMETRY)));
        sb.Append(string.Format(REFLECTION_RED, (Uses(RR, DISABLE_RR) ? Lookup(RR, RR, n, twoSided) : UNIT)));
        sb.Append(string.Format(REFLECTION_GREEN, (Uses(RG, DISABLE_RG) ? Lookup(RG, RG, n, twoSided) : COPY_REFLECTION)));
        sb.Append(string.Format(REFLECTION_BLUE, (Uses(RB, DISABLE_RB) ? Lookup(RB, RB, n, twoSided) : COPY_REFLECTION)));
        sb.Append(string.Format(DISTRIBUTION_B, (Uses(D1, DISABLE_D1) ? Lookup(D1, D1, n, twoSided) : UNIT)));
        sb.Append(string.Format(SECOND_SPECULAR, b + 1, (HasAny(flags, GEO_B) ? APPLY_GEOMETRY : NO_GEOMETRY)));
    }

    private static void _EmitFresnel(StringBuilder sb, uint config0, int n, bool twoSided,
        Func<int, int, int, bool, string> Lookup, Func<int, int, bool> Uses)
    {
        var fresnel = Extract(config0, FRESNEL_SHIFT, FRESNEL_MASK);
        if (!Uses(FR, DISABLE_FR) || fresnel == 0) return;

        sb.Append(string.Format(FRESNEL, Lookup(FR, FR, n, twoSided)));
        if (HasAny(fresnel, DIFFUSE_MASK)) sb.Append(DIFFUSE_ALPHA);
        if (!HasAny(fresnel, SPECULAR_MASK)) return;

        sb.Append(SPECULAR_ALPHA);
    }
}
