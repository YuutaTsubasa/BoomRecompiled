using static BitHelper;
using System.Text;

namespace Boom.Ctr.Gpu;

public static partial class PicaShader
{
    private const int CHANNELS = 4, POS_Y = 1, POS_Z = 2, POS_W = 3, COLOR_G = 9, COLOR_B = 10, COLOR_A = 11;
    private const int TC0_Y = 13, TC1_Y = 15, TC2_Y = 23, QUAT_Y = 5, QUAT_Z = 6, QUAT_W = 7, VIEW_Y = 19;
    private const int VIEW_Z = 20, OP_SHIFT = 26, LANE_MASK = 3, LANE_X = 6, LANE_Y = 4, LANE_Z = 2;
    private const int LANE_W = 0, CONST_BASE = 0x20, OFFSET_X = 1, OFFSET_Y = 2, OFFSET_LOOP = 3, NEG_A = 4;
    private const int SWIZZLE_A = 5, NEG_B = 13, SWIZZLE_B = 14, NEG_C = 22, SWIZZLE_C = 23;
    private const int SWIZZLE_MASK = 0xFF, WRITE_Z = 2, WRITE_W = 1, TEMP_BASE = 0x10, REF_X = 25, REF_Y = 24;
    private const int CONDITION_SHIFT = 22, CONDITION_MASK = 3, AND_TEST = 1, X_TEST = 2, NE = 1, LT = 2;
    private const int LE = 3, GT = 4, GE = 5, DEST_SHIFT = 10, DEST_MASK = 0xFFF, COUNT_MASK = 0xFF;
    private const int NOP = 0x21, EMIT = 0x2A, SET_EMIT = 0x2B, END = 0x22, BREAKC = 0x23, BREAK = 0x20;
    private const int CALLU = 0x26, IFU = 0x27, IFC = 0x28, LOOP = 0x29, LOOP_MASK = 3, JMPU = 0x2D;
    private const int JMPC = 0x2C, MAD = 0x38, CALL = 0x24, CALLC = 0x25, BOOL_SHIFT = 22, BOOL_MASK = 0xF;
    private const int MAD_MASK = 0x38, MADI = 0x30, MAD_DESCRIPTOR = 0x1F, MAD_OFFSET = 22, MAD_A = 17;
    private const int MADI_B = 12, MAD_B = 10, MAD_C = 5, THIRD_SOURCE = 3, MAD_DEST = 24, DESCRIPTOR = 0x7F;
    private const int SOURCE_OFFSET = 19, OFFSET_MASK = 3, INV_A = 14, SOURCE_A = 12;
    private const int EXTENDED_REGISTER = 0x7F, FIRST_SOURCE = 1, SOURCE_B = 7, SECOND_SOURCE = 2;
    private const int RESULT_SHIFT = 21, REGISTER_MASK = 0x1F, COMPARE_MASK = 0x3E, CMP = 0x2E, DP3 = 0x01;
    private const int DP4 = 0x02, DPH = 0x03, DPHI = 0x18, DST = 0x04, DSTI = 0x19, EX2 = 0x05, LG2 = 0x06;
    private const int MUL = 0x08, SGE = 0x09, SGEI = 0x1A, SLT = 0x0A, SLTI = 0x1B, FLR = 0x0B, MAX = 0x0C;
    private const int MIN = 0x0D, RCP = 0x0E, RSQ = 0x0F, MOV = 0x13, MOVA = 0x12, WRITE_X = 8, WRITE_Y = 4;
    private const int LITP = 0x07, COMPARE_X = 24, COMPARE_Y = 21, RELATION_MASK = 7, FLOAT24_MASK = 0xFFFFFF;
    private const int SIGN_BIT = 23, FLAG = 1, EXP_SHIFT = 16, MANTISSA_MASK = 0xFFFF;
    private const int MAGNITUDE_MASK = 0x7FFFFF, EXP_MASK = 0x7F;
    private const uint MAX_EXP = 0xFFu;
    private const int FLOAT_SIGN = 31, BIAS_DELTA = 64, FLOAT_EXP = 23, MANTISSA_SHIFT = 7;

    public const int SEM_POSITION = 0, SEM_QUAT = 4, SEM_COLOR = 8, SEM_TC0 = 12, SEM_TC1 = 14, SEM_TC0_W = 16, SEM_VIEW = 18, SEM_TC2 = 22;

    public const string VERTEX_HEADER = "#version 450\n" + Graphics.ShaderPrelude.GLSL + """
        layout(std430, binding = 0) readonly buffer Vertices { vec4 vtx[]; };
        layout(std140, binding = 1) uniform Vs { vec4 c[96]; ivec4 ints[4]; uvec4 misc; vec4 projection; };
        layout(location = 0) out vec4 vColor;
        layout(location = 1) out vec4 vTc01;
        layout(location = 2) out vec4 vTc2;
        layout(location = 3) out vec4 vQuat;
        layout(location = 4) out vec4 vView;
        invariant gl_Position;
        #ifdef VULKAN
        float picaDot4(vec4 a, vec4 b) {
            return fma(a.w, b.w, fma(a.z, b.z, fma(a.y, b.y, a.x * b.x)));
        }
        #else
        #define picaDot4 dot
        #endif
        """;

    public static string Translate(uint[] code, uint[] swizzle, int entry, byte[] outputs)
    {
        var finals = new HashSet<int>();
        var reachable = _Reachable(code, entry, finals);
        var sb = new StringBuilder(VERTEX_HEADER);
        sb.Append(START_SHADER);
        sb.Append(string.Format(ENTRY_PC, entry));
        sb.Append(DISPATCH);
        var sorted = reachable.OrderBy(x => x).ToList();
        Enumerable.Range(0, sorted.Count).ToList().ForEach(k =>
        {
            var pc = sorted[k];
            sb.Append(string.Format(CASE_LABEL, pc));
            var flow = _Emit(sb, code, swizzle, pc);
            var next = pc + 1;
            var canFall = !flow && k + 1 < sorted.Count && sorted[k + 1] == next && !finals.Contains(next);
            if (!flow && !canFall) sb.Append(string.Format(NEXT_PC, next));
        });

        sb.Append(END_DISPATCH);
        var comp = COMPONENTS;
        string Sem(int sem, string fallback)
        {
            int i = Array.IndexOf(outputs, (byte)sem);
            return i < 0 ? fallback : string.Format(OUTPUT_COMPONENT, i / CHANNELS, comp[i % CHANNELS]);
        }

        sb.Append(string.Format(POSITION, Sem(SEM_POSITION, ZERO_FLOAT), Sem(POS_Y, ZERO_FLOAT), Sem(POS_Z, ZERO_FLOAT), Sem(POS_W, UNIT_FLOAT)));
        sb.Append(PROJECT);
        sb.Append(string.Format(COLOR, Sem(SEM_COLOR, ZERO_FLOAT), Sem(COLOR_G, ZERO_FLOAT), Sem(COLOR_B, ZERO_FLOAT), Sem(COLOR_A, ZERO_FLOAT)));
        sb.Append(string.Format(TEX_COORDS, Sem(SEM_TC0, ZERO_FLOAT), Sem(TC0_Y, ZERO_FLOAT), Sem(SEM_TC1, ZERO_FLOAT), Sem(TC1_Y, ZERO_FLOAT)));
        sb.Append(string.Format(TEX_COORDS_EXTRA, Sem(SEM_TC2, ZERO_FLOAT), Sem(TC2_Y, ZERO_FLOAT), Sem(SEM_TC0_W, ZERO_FLOAT)));
        sb.Append(string.Format(QUATERNION, Sem(SEM_QUAT, ZERO_FLOAT), Sem(QUAT_Y, ZERO_FLOAT), Sem(QUAT_Z, ZERO_FLOAT), Sem(QUAT_W, ZERO_FLOAT)));
        sb.Append(string.Format(VIEW, Sem(SEM_VIEW, ZERO_FLOAT), Sem(VIEW_Y, ZERO_FLOAT), Sem(VIEW_Z, ZERO_FLOAT)));
        sb.Append(FINISH);
        return sb.ToString();
    }

    private static uint _Op(uint w) => ShiftRight(w, OP_SHIFT);

    private static HashSet<int> _Reachable(uint[] code, int entry, HashSet<int> finals)
    {
        var seen = new HashSet<int>();
        var work = new Queue<int>();
        void Enqueue(int pc)
        {
            if (pc < 0 || pc >= code.Length || !seen.Add(pc)) return;

            work.Enqueue(pc);
        }

        Enqueue(entry);
        Enumerable.Range(0, code.Length).Any(_ =>
        {
            if (!work.TryDequeue(out int pc)) return true;

            _Successors(code[pc], pc, finals, Enqueue);
            return false;
        });
        return seen;
    }

    private static void _Successors(uint w, int pc, HashSet<int> finals, Action<int> enqueue)
    {
        var op = _Op(w);
        int dest = (int)Extract(w, DEST_SHIFT, DEST_MASK), num = (int)Mask(w, COUNT_MASK);
        switch (op)
        {
            case END: return;
            case CALL or CALLC or CALLU:
                finals.Add(dest + num);
                enqueue(dest);
                break;
            case IFU or IFC:
                finals.Add(dest);
                finals.Add(dest + num);
                enqueue(dest);
                enqueue(dest + num);
                break;
            case LOOP:
                finals.Add(dest + 1);
                enqueue(dest + 1);
                break;
            case JMPC or JMPU: enqueue(dest); break;
        }

        enqueue(pc + 1);
    }

    private static string _Swz(uint s)
    {
        const string c = "xyzw";
        char Component(int shift) => c[(int)Extract(s, shift, LANE_MASK)];
        return new string([Component(LANE_X), Component(LANE_Y), Component(LANE_Z), Component(LANE_W)]);
    }

    private static string _Reg(int reg, string offset)
    {
        if (reg < TEMP_BASE) return string.Format(INPUT, reg);

        if (reg < CONST_BASE) return string.Format(TEMPORARY, reg - TEMP_BASE);

        return offset.Length == 0 ? string.Format(CONSTANT, reg - CONST_BASE) : string.Format(RELATIVE_CONSTANT, reg - CONST_BASE, offset);
    }

    private static string _Offset(uint idx) => idx switch { OFFSET_X => ADDRESS_X, OFFSET_Y => ADDRESS_Y, OFFSET_LOOP => LOOP_INDEX, _ => EMPTY };

    private static string _Source(int reg, uint desc, int which, string offset)
    {
        var (neg, swz) = which switch
        {
            FIRST_SOURCE => (Extract(desc, NEG_A, FLAG), Extract(desc, SWIZZLE_A, SWIZZLE_MASK)),
            SECOND_SOURCE => (Extract(desc, NEG_B, FLAG), Extract(desc, SWIZZLE_B, SWIZZLE_MASK)),
            _ => (Extract(desc, NEG_C, FLAG), Extract(desc, SWIZZLE_C, SWIZZLE_MASK)),
        };
        var s = string.Format(SWIZZLE, _Reg(reg, offset), _Swz(swz));
        return neg != 0 ? string.Format(NEGATE, s) : s;
    }

    private static string _Mask(uint desc)
    {
        var m = EMPTY;
        if (HasAny(desc, WRITE_X)) m += X_COMPONENT;
        if (HasAny(desc, WRITE_Y)) m += Y_COMPONENT;
        if (HasAny(desc, WRITE_Z)) m += Z_COMPONENT;
        if (HasAny(desc, WRITE_W)) m += W_COMPONENT;
        return m;
    }

    private static string _Dest(uint d) => d < TEMP_BASE ? string.Format(OUTPUT, d) : string.Format(TEMPORARY, d - TEMP_BASE);

    private static string _Condition(uint w)
    {
        var refx = Extract(w, REF_X, FLAG) != 0 ? TRUE : FALSE;
        var refy = Extract(w, REF_Y, FLAG) != 0 ? TRUE : FALSE;
        return Extract(w, CONDITION_SHIFT, CONDITION_MASK) switch
        {
            0 => string.Format(EITHER, refx, refy),
            AND_TEST => string.Format(BOTH, refx, refy),
            X_TEST => string.Format(TEST_X, refx),
            _ => string.Format(TEST_Y, refy),
        };
    }

    private static string _Compare(uint op, string a, string b) => op switch
    {
        0 => string.Format(COMPARE_EQ, a, b), NE => string.Format(COMPARE_NE, a, b), LT => string.Format(COMPARE_LT, a, b), LE => string.Format(COMPARE_LE, a, b), GT => string.Format(COMPARE_GT, a, b), GE => string.Format(COMPARE_GE, a, b), _ => TRUE,
    };

    private static void _Push(StringBuilder sb, string final, string ret, string count = DEFAULT_COUNT, string inc = DEFAULT_COUNT, string loop = DEFAULT_COUNT) =>
        sb.Append(string.Format(PUSH, final, ret, count, inc, loop));

    private static bool _Emit(StringBuilder sb, uint[] code, uint[] swizzle, int pc)
    {
        var w = code[pc];
        var op = _Op(w);
        int dest = (int)Extract(w, DEST_SHIFT, DEST_MASK), num = (int)Mask(w, COUNT_MASK);

        if (op is >= BREAK and <= JMPU)
            return _Flow(sb, op, w, dest, num, pc);

        if (Mask(op, MAD_MASK) is MAD or MADI) return _MultiplyAdd(sb, swizzle, op, w);

        return _Arithmetic(sb, swizzle, op, w);
    }

    private static bool _Flow(StringBuilder sb, uint op, uint w, int dest, int num, int pc)
    {
        switch (op)
        {
            case NOP: return false;
            case EMIT or SET_EMIT: return false;
            case END: sb.Append(RETURN); return true;
            case BREAK or BREAKC:
                sb.Append(string.Format(BREAK_LOOP, (op == BREAK ? TRUE : _Condition(w))));
                return false;
            case CALL or CALLC or CALLU:
            {
                return _Call(sb, op, w, dest, num, pc);
            }
            case IFU or IFC:
            {
                var cond = op == IFC ? _Condition(w) : string.Format(BOOLEAN_TEST, Extract(w, BOOL_SHIFT, BOOL_MASK));
                sb.Append(string.Format(IF_BEGIN, cond));
                _Push(sb, $"{dest}", $"{dest + num}");
                sb.Append(string.Format(IF_ELSE, pc + 1));
                if (num != 0) _Push(sb, $"{dest + num}", $"{dest + num}");
                sb.Append(string.Format(IF_END, dest));
                return true;
            }
            case LOOP:
            {
                var i = Extract(w, BOOL_SHIFT, LOOP_MASK);
                sb.Append(string.Format(INIT_LOOP, i));
                _Push(sb, $"{dest + 1}", $"{dest + 1}", string.Format(LOOP_COUNT, i), string.Format(LOOP_STEP, i), $"{pc + 1}");
                sb.Append(string.Format(NEXT_PC, pc + 1));
                return true;
            }
            case JMPC or JMPU:
            {
                return _Jump(sb, op, w, dest, num);
            }
        }

        return false;
    }

    private static bool _Jump(StringBuilder sb, uint op, uint w, int dest, int num)
    {
        var cond = op == JMPC ? _Condition(w) : string.Format(JUMP_TEST, Extract(w, BOOL_SHIFT, BOOL_MASK), (!HasAny(num, FLAG) ? NOT_EQUAL : EQUAL));
        sb.Append(string.Format(JUMP, cond, dest));
        return false;
    }

    private static bool _Call(StringBuilder sb, uint op, uint w, int dest, int num, int pc)
    {
        var cond = op switch
        {
            CALL => TRUE,
            CALLC => _Condition(w),
            _ => string.Format(BOOLEAN_TEST, Extract(w, BOOL_SHIFT, BOOL_MASK))
        };
        sb.Append(string.Format(IF_BEGIN, cond));
        _Push(sb, $"{dest + num}", $"{pc + 1}");
        sb.Append(string.Format(CALL_TARGET, dest));
        return false;
    }

    private static bool _MultiplyAdd(StringBuilder sb, uint[] swizzle, uint op, uint w)
    {
        var inverted = Mask(op, MAD_MASK) == MADI;
        var desc = swizzle[Mask(w, MAD_DESCRIPTOR)];
        var off = _Offset(Extract(w, MAD_OFFSET, OFFSET_MASK));
        var s1 = _Source((int)Extract(w, MAD_A, REGISTER_MASK), desc, FIRST_SOURCE, EMPTY);
        string s2, s3;
        if (inverted)
        {
            s2 = _Source((int)Extract(w, MADI_B, REGISTER_MASK), desc, SECOND_SOURCE, EMPTY);
            s3 = _Source((int)Extract(w, MAD_C, EXTENDED_REGISTER), desc, THIRD_SOURCE, off);
        }
        else
        {
            s2 = _Source((int)Extract(w, MAD_B, EXTENDED_REGISTER), desc, SECOND_SOURCE, off);
            s3 = _Source((int)Extract(w, MAD_C, REGISTER_MASK), desc, THIRD_SOURCE, EMPTY);
        }

        _Write(sb, Extract(w, MAD_DEST, REGISTER_MASK), desc, string.Format(MULTIPLY_ADD, s1, s2, s3));
        return false;
    }

    private static bool _Arithmetic(StringBuilder sb, uint[] swizzle, uint op, uint w)
    {
        var desc = swizzle[Mask(w, DESCRIPTOR)];
        var off = _Offset(Extract(w, SOURCE_OFFSET, OFFSET_MASK));
        var inverted = op is >= DPHI and <= SLTI;
        string s1, s2;
        if (inverted)
        {
            s1 = _Source((int)Extract(w, INV_A, REGISTER_MASK), desc, FIRST_SOURCE, EMPTY);
            s2 = _Source((int)Extract(w, SOURCE_B, EXTENDED_REGISTER), desc, SECOND_SOURCE, off);
        }
        else
        {
            s1 = _Source((int)Extract(w, SOURCE_A, EXTENDED_REGISTER), desc, FIRST_SOURCE, off);
            s2 = _Source((int)Extract(w, SOURCE_B, REGISTER_MASK), desc, SECOND_SOURCE, EMPTY);
        }

        var d = Extract(w, RESULT_SHIFT, REGISTER_MASK);
        if (Mask(op, COMPARE_MASK) == CMP)
        {
            _EmitComparison(sb, w, s1, s2);
            return false;
        }

        var e = _Expression(op, s1, s2);
        if (op == MOVA)
        {
            if (HasAny(desc, WRITE_X)) sb.Append(string.Format(SET_ADDRESS_X, s1));
            if (HasAny(desc, WRITE_Y)) sb.Append(string.Format(SET_ADDRESS_Y, s1));
            return false;
        }

        if (op == LITP) sb.Append(string.Format(SET_LIGHT_FLAGS, s1, s1));
        if (e is null)
        {
            sb.Append(string.Format(UNSUPPORTED, op));
            return false;
        }

        _Write(sb, d, desc, e);
        return false;
    }

    private static string? _Expression(uint op, string s1, string s2)
    {
        return op switch
        {
            0x00 => string.Format(ADD, s1, s2),
            DP3 => string.Format(DOT_XYZ, s1, s2),
            DP4 => string.Format(DOT_XYZW, s1, s2),
            DPH or DPHI => string.Format(DOT_HOMOGENEOUS, s1, s2),
            DST or DSTI => string.Format(DISTANCE, s1, s2, s1, s2),
            EX2 => string.Format(EXPONENT, s1),
            LG2 => string.Format(LOGARITHM, s1),
            LITP => string.Format(LIGHTING, s1, s1, s1),
            MUL => string.Format(MULTIPLY, s1, s2),
            SGE or SGEI => string.Format(GREATER_EQUAL, s1, s2),
            SLT or SLTI => string.Format(LESS_THAN, s1, s2),
            FLR => string.Format(FLOOR, s1),
            MAX => string.Format(MAXIMUM, s2, s1, s1, s2),
            MIN => string.Format(MINIMUM, s2, s1, s1, s2),
            RCP => string.Format(RECIPROCAL, s1),
            RSQ => string.Format(RECIPROCAL_ROOT, s1),
            MOV => s1,
            _ => null,
        };
    }

    private static void _EmitComparison(StringBuilder sb, uint w, string s1, string s2)
    {
        var cx = Extract(w, COMPARE_X, RELATION_MASK);
        var cy = Extract(w, COMPARE_Y, RELATION_MASK);
        sb.Append(string.Format(SET_COMPARISON, _Compare(cx, string.Format(CHANNEL_X, s1), string.Format(CHANNEL_X, s2)), _Compare(cy, string.Format(CHANNEL_Y, s1), string.Format(CHANNEL_Y, s2))));
    }

    private static void _Write(StringBuilder sb, uint dest, uint desc, string expr)
    {
        var m = _Mask(desc);
        if (m.Length == 0) return;

        sb.Append(string.Format(ASSIGN, _Dest(dest), m, expr, m));
    }

    public static float Float24(uint raw)
    {
        raw = Mask(raw, FLOAT24_MASK);
        var sign = Extract(raw, SIGN_BIT, FLAG);
        var exp = Extract(raw, EXP_SHIFT, EXP_MASK);
        var mant = Mask(raw, MANTISSA_MASK);
        uint bits;
        if (!HasAny(raw, MAGNITUDE_MASK)) bits = ShiftLeft(sign, FLOAT_SIGN);
        else if (exp == EXP_MASK) bits = Combine(Combine(ShiftLeft(sign, FLOAT_SIGN), ShiftLeft(MAX_EXP, FLOAT_EXP)), ShiftLeft(mant, MANTISSA_SHIFT));
        else bits = Combine(Combine(ShiftLeft(sign, FLOAT_SIGN), ShiftLeft(exp + BIAS_DELTA, FLOAT_EXP)), ShiftLeft(mant, MANTISSA_SHIFT));
        return BitConverter.UInt32BitsToSingle(bits);
    }
}
