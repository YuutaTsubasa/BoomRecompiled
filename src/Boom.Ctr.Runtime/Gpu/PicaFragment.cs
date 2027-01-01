using static BitHelper;
using System.Text;

namespace Boom.Ctr.Gpu;

public static partial class PicaFragment
{
    public readonly record struct Stage(uint Source, uint Operand, uint Mode, uint Scale);
    public readonly record struct Signature(Stage First, Stage Second, Stage Third, Stage Fourth, Stage Fifth, Stage Sixth,
        uint Buffer, uint Textures, uint TypeA, uint TypeB, uint TypeC, uint Alpha, PicaLighting.Signature? Lights);

    private const int BUFFER_MASK = 0xFF0F, CONFIG_MASK = 0x2007, TEX_B_REG = 0x93, TEX_C_REG = 0x9B;
    private const int TEST_MASK = 0x71, TEX_CONFIG = 0x80, TEX_A_REG = 0x83, TYPE_SHIFT = 28, TYPE_MASK = 7;
    private const int ENABLE_A = 1, CUBE = 1, PROJECTED = 3, ENABLE_B = 2, ENABLE_C = 4;
    private const int SHARED_COORDS = 0x2000, BUFFER_REG = 0xE0, ALPHA_TEST = 0x104, TEST_ENABLE = 1;
    private const int FUNCTION_SHIFT = 4, FUNCTION_MASK = 7, PASS = 1, EQ = 2, NE = 3, LT = 4, LE = 5, GT = 6;
    private const int MODE_REG = 2, SCALE_REG = 4, RGB_B = 4, RGB_C = 8, ALPHA_B = 20, ALPHA_C = 24;
    private const int SOURCE_COUNT = 3, ALPHA_BASE = 12, OPERAND_BITS = 4, ALPHA_MASK = 7, NIBBLE = 0xF;
    private const int ALPHA_A = 16, SCALE_MASK = 3, RGB_UPDATE = 8, UPDATE_STAGES = 4, ALPHA_UPDATE = 12;
    private const int FLAG = 1, SRC_PRIMARY = 1, SRC_SECONDARY = 2, SRC_TEX_A = 3, SRC_TEX_B = 4;
    private const int SRC_TEX_C = 5, SRC_PROCEDURAL = 6, SRC_BUFFER = 0xD, SRC_CONSTANT = 0xE;
    private const int SRC_PREVIOUS = 0xF, INVERT_RGB = 1, USE_ALPHA = 2, INVERT_ALPHA = 3, USE_RED = 4;
    private const int INVERT_RED = 5, USE_GREEN = 8, INVERT_GREEN = 9, USE_BLUE = 0xC, INVERT_BLUE = 0xD;
    private const int ALPHA_INVERSE = 1, ALPHA_RED = 2, ALPHA_RED_INVERSE = 3, ALPHA_GREEN = 4;
    private const int ALPHA_GREEN_INVERSE = 5, ALPHA_BLUE = 6, OP_PRODUCT = 1, OP_SUM = 2, OP_SIGNED_SUM = 3;
    private const int OP_INTERPOLATE = 4, OP_DIFFERENCE = 5, DOT_RGB = 6, DOT_RGBA = 7, OP_MULTIPLY_ADD = 8;
    private const int OP_ADD_MULTIPLY = 9, B = 1, C = 2;

    public static readonly int[] STAGE_BASE = [0xC0, 0xC8, 0xD0, 0xD8, 0xF0, 0xF8];

    public static Signature Capture(uint[] r)
    {
        Stage Read(int b) => new(r[b], r[b + 1], r[b + MODE_REG], r[b + SCALE_REG]);

        if (STAGE_BASE is not [var a, var b, var c, var d, var e, var f]) throw new InvalidOperationException();

        return new(Read(a), Read(b), Read(c), Read(d), Read(e), Read(f),
            Mask(r[BUFFER_REG], BUFFER_MASK), Mask(r[TEX_CONFIG], CONFIG_MASK), ShiftRight(r[TEX_A_REG], TYPE_SHIFT),
            ShiftRight(r[TEX_B_REG], TYPE_SHIFT), ShiftRight(r[TEX_C_REG], TYPE_SHIFT), Mask(r[ALPHA_TEST], TEST_MASK),
            PicaLighting.Capture(r));
    }

    public static string Key(uint[] r)
    {
        var sb = new StringBuilder();
        Array.ForEach(STAGE_BASE, b => sb.Append(string.Format(STAGE_KEY, r[b], r[b + 1], r[b + MODE_REG], r[b + SCALE_REG])));
        sb.Append(string.Format(FRAGMENT_KEY, Mask(r[BUFFER_REG], BUFFER_MASK), Mask(r[TEX_CONFIG], CONFIG_MASK), ShiftRight(r[TEX_A_REG], TYPE_SHIFT), ShiftRight(r[TEX_B_REG], TYPE_SHIFT), ShiftRight(r[TEX_C_REG], TYPE_SHIFT), Mask(r[ALPHA_TEST], TEST_MASK), PicaLighting.Key(r)));
        return sb.ToString();
    }

    public const string UNIFORMS = """
        layout(std140, binding = 2) uniform Fs {
            vec4 konst[6];
            vec4 bufferInit;
            vec4 alphaRef;
            vec4 lightPrimary;
        };
        """;

    public static string Generate(uint[] r)
    {
        var sb = new StringBuilder(VERSION);
        sb.Append(UNIFORMS).Append(NEWLINE).Append(PicaLighting.DECLARATIONS);
        sb.Append(INPUTS);
        var texConfig = r[TEX_CONFIG];
        var type0 = Extract(r[TEX_A_REG], TYPE_SHIFT, TYPE_MASK);
        if (!HasAny(texConfig, ENABLE_A)) sb.Append(OFF_A);
        else sb.Append(type0 switch
        {
            CUBE => CUBE_A,
            PROJECTED => PROJECT_A,
            _ => SAMPLE_A
        });
        sb.Append(!HasAny(texConfig, ENABLE_B) ? OFF_B : SAMPLE_B);
        if (!HasAny(texConfig, ENABLE_C)) sb.Append(OFF_C);
        else sb.Append(HasAny(texConfig, SHARED_COORDS) ? SAMPLE_C_SHARED : SAMPLE_C);
        sb.Append(INIT_LIGHT);
        if (PicaLighting.Enabled(r)) sb.Append(PicaLighting.Generate(r));
        sb.Append(INIT_COMBINER);

        var update = r[BUFFER_REG];
        Array.ForEach(STAGES, s => _AppendStage(sb, r, update, s));

        var at = r[ALPHA_TEST];
        if (HasAny(at, TEST_ENABLE))
        {
            var test = Extract(at, FUNCTION_SHIFT, FUNCTION_MASK) switch
            {
                0 => NEVER, PASS => ALWAYS, EQ => EQUAL, NE => DIFFERENT, LT => LESS, LE => AT_MOST, GT => GREATER, _ => AT_LEAST,
            };
            sb.Append(string.Format(DISCARD_ALPHA, test));
        }

        sb.Append(REPLACE_DEPTH);
        sb.Append(KEEP_DEPTH);
        sb.Append(FINISH);
        return sb.ToString();
    }

    private static readonly int[] STAGES = [0, 1, 2, 3, 4, 5], SOURCES = [0, 1, 2];

    private static void _AppendStage(StringBuilder sb, uint[] r, uint update, int s)
    {
        var b = STAGE_BASE[s];
        uint src = r[b], ops = r[b + 1], comb = r[b + MODE_REG], scale = r[b + SCALE_REG];
        var srcRgb = new[] { _Source(Mask(src, NIBBLE), s), _Source(Extract(src, RGB_B, NIBBLE), s), _Source(Extract(src, RGB_C, NIBBLE), s) };
        var srcA = new[] { _Source(Extract(src, ALPHA_A, NIBBLE), s), _Source(Extract(src, ALPHA_B, NIBBLE), s), _Source(Extract(src, ALPHA_C, NIBBLE), s) };
        var rgb = new string[SOURCE_COUNT];
        var a = new string[SOURCE_COUNT];
        Array.ForEach(SOURCES, i =>
        {
            rgb[i] = _RgbOperand(Extract(ops, i * OPERAND_BITS, NIBBLE), srcRgb[i]);
            a[i] = _AlphaOperand(Extract(ops, ALPHA_BASE + i * OPERAND_BITS, ALPHA_MASK), srcA[i]);
        });

        var cr = _Combine(Mask(comb, NIBBLE), rgb, RGB_TYPE);
        var ca = Extract(comb, ALPHA_A, NIBBLE);
        string alpha;
        if (ca is DOT_RGB or DOT_RGBA) alpha = DOT_RESULT;
        else alpha = _Combine(ca, a, ALPHA_TYPE);
        var sr = SignedFlag((int)Mask(scale, SCALE_MASK));
        var sa = SignedFlag((int)Extract(scale, ALPHA_A, SCALE_MASK));
        sb.Append(string.Format(STAGE_BEGIN, s));
        sb.Append(string.Format(CLAMP_COLOR, cr, sr));
        if (alpha == DOT_RESULT) sb.Append(COPY_COLOR);
        else sb.Append(string.Format(CLAMP_ALPHA, alpha, sa));
        sb.Append(SAVE_RESULT);
        sb.Append(COPY_BUFFER);
        if (s < UPDATE_STAGES && Extract(update, RGB_UPDATE + s, FLAG) != 0) sb.Append(SAVE_RGB);
        if (s < UPDATE_STAGES && Extract(update, ALPHA_UPDATE + s, FLAG) != 0) sb.Append(SAVE_ALPHA);
        sb.Append(END_STAGE);
    }

    private static string _Source(uint s, int stage) => s switch
    {
        0 => PRIMARY,
        SRC_PRIMARY => FRAG_PRIMARY,
        SRC_SECONDARY => FRAG_SECONDARY,
        SRC_TEX_A => TEX_A,
        SRC_TEX_B => TEX_B,
        SRC_TEX_C => TEX_C,
        SRC_PROCEDURAL => BLACK,
        SRC_BUFFER => BUFFER,
        SRC_CONSTANT => string.Format(CONSTANT, stage),
        SRC_PREVIOUS => PREVIOUS,
        _ => PREVIOUS,
    };

    private static string _RgbOperand(uint op, string s) => op switch
    {
        0 => string.Format(RGB, s),
        INVERT_RGB => string.Format(INVERSE_RGB, s),
        USE_ALPHA => string.Format(AAA, s),
        INVERT_ALPHA => string.Format(INVERSE_AAA, s),
        USE_RED => string.Format(RRR, s),
        INVERT_RED => string.Format(INVERSE_RRR, s),
        USE_GREEN => string.Format(GGG, s),
        INVERT_GREEN => string.Format(INVERSE_GGG, s),
        USE_BLUE => string.Format(BBB, s),
        INVERT_BLUE => string.Format(INVERSE_BBB, s),
        _ => string.Format(RGB, s),
    };

    private static string _AlphaOperand(uint op, string s) => op switch
    {
        0 => string.Format(ALPHA, s),
        ALPHA_INVERSE => string.Format(INVERSE_ALPHA, s),
        ALPHA_RED => string.Format(RED, s),
        ALPHA_RED_INVERSE => string.Format(INVERSE_RED, s),
        ALPHA_GREEN => string.Format(GREEN, s),
        ALPHA_GREEN_INVERSE => string.Format(INVERSE_GREEN, s),
        ALPHA_BLUE => string.Format(BLUE, s),
        _ => string.Format(INVERSE_BLUE, s),
    };

    private static string _Combine(uint op, string[] x, string type)
    {
        var half = type == RGB_TYPE ? RGB_HALF : SCALAR_HALF;
        var one = type == RGB_TYPE ? RGB_FULL : SCALAR_FULL;
        return op switch
        {
            0 => x[0],
            OP_PRODUCT => string.Format(PRODUCT, x[0], x[B]),
            OP_SUM => string.Format(SUM, x[0], x[B]),
            OP_SIGNED_SUM => string.Format(SIGNED_SUM, x[0], x[B], half),
            OP_INTERPOLATE => string.Format(INTERPOLATE, x[0], x[C], x[B], one, x[C]),
            OP_DIFFERENCE => string.Format(DIFFERENCE, x[0], x[B]),
            DOT_RGB or DOT_RGBA => type == RGB_TYPE ? string.Format(DOT_PRODUCT, x[0], x[B]) : x[0],
            OP_MULTIPLY_ADD => string.Format(MULTIPLY_ADD, x[0], x[B], x[C]),
            OP_ADD_MULTIPLY => string.Format(ADD_MULTIPLY, x[0], x[B], one, x[C]),
            _ => x[0],
        };
    }
}
