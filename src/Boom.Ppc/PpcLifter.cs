using Boom.Formats.Wiiu;
using static System.String;

namespace Boom.Ppc;

public static partial class PpcLifter
{
    private sealed class UnsupportedException(string message) : Exception(message);

    private static Exception _No(string what) => new UnsupportedException(what);

    public static PpcLifted Lift(RpxImage image, uint addr)
    {
        var w = image.Read32(addr);
        var x = new Ctx(image, addr, w);
        try
        {
            return _Decode(x);
        }
        catch (UnsupportedException e)
        {
            return x.Undefined(e.Message);
        }
    }

    private readonly record struct Ctx(RpxImage Image, uint Addr, uint W)
    {
        public int Op => BitHelper.Opcode(W);
        public int D => BitHelper.D(W);
        public int A => BitHelper.A(W);
        public int B => BitHelper.B(W);
        public int C => BitHelper.C(W);
        public int Xo10 => BitHelper.Xo10(W);
        public int Xo9 => BitHelper.Xo9(W);
        public int Xo5 => BitHelper.Xo5(W);
        public bool Rc => BitHelper.Record(W);
        public bool Oe => BitHelper.Overflow(W);
        public short Simm => (short)W;
        public uint Uimm => BitHelper.Immediate(W);

        public PpcLifted Make(string code, PpcFlow flow = PpcFlow.Next, uint target = 0,
            string? cond = null, string? import = null, string? note = null) =>
            new(Addr, W, code, flow, target, cond, import, note);

        private const string UNDEFINED_INSTRUCTION = "throw Guest.Undefined(c, {0}, {1}, \"{2}\");";

        public PpcLifted Undefined(string why) =>
            new(Addr, W, Format(UNDEFINED_INSTRUCTION, _Hex(Addr), _Hex(W), why), PpcFlow.Undefined, NO_TARGET, null, null, why);
    }

    private const uint NO_TARGET = 0;
    private const int REGISTER_COUNT = 32;
    private const int MAX_STRING_BYTES = 32;
    private const int WORD_SIZE = 4;
    private const int BITS_PER_BYTE = 8;
    private const int LAST_BIT = 31;
    private const int TOP_FIELD_SHIFT = 28;
    private const int FIELD_WIDTH = 4;
    private const int TIME_BASE_UPPER = 269;
    private const int XER = 1;
    private const int LR = 8;
    private const int CTR = 9;
    private const int GQR_ALIAS_START = 912;
    private const int GQR_ALIAS_END = 919;
    private const int GQR_START = 896;
    private const int GQR_END = 903;

    private static readonly string[] GPRS = _RegisterNames(GENERAL_REGISTER);
    private static readonly string[] FPRS = _RegisterNames(FLOAT_REGISTER);
    private static readonly string[] PAIRED_SINGLES = _RegisterNames(PAIRED_REGISTER);

    private static string[] _RegisterNames(string template) =>
        Enumerable.Range(0, REGISTER_COUNT).Select(index => Format(template, index)).ToArray();

    private static string _Hex(uint v) => Format(HEX_WORD, v);
    private static string _R(int n) => GPRS[n];
    private static string _Base(int n) => n == 0 ? ZERO_BASE : _R(n);
    private static string _F(int n) => FPRS[n];
    private static string _P(int n) => PAIRED_SINGLES[n];
    private static string _Cr0(string v) => Format(RECORD_RESULT, v);
    private static string _Single(string v) => Format(ROUND_SINGLE, v);

    private static PpcLifted _AddImmediate(Ctx x, uint value)
    {
        var operand = _Hex(value);
        var result = x.A == 0 ? Format(ASSIGN, _R(x.D), operand) : Format(ASSIGN_SUM, _R(x.D), _R(x.A), operand);
        return x.Make(result);
    }

    private static PpcLifted _Decode(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        switch (x.Op)
        {
            case TWI:
                return x.Make(Format(TRAP_IMMEDIATE, d, _R(a), x.Simm, _Hex(x.Addr)));
            case PAIRED_GROUP: return _Paired(x);
            case MULLI: return x.Make(Format(MULTIPLY_IMMEDIATE, _R(d), _R(a), x.Simm));
            case SUBFIC: return x.Make(Format(SUBTRACT_IMMEDIATE, _R(d), _R(a), _Hex((uint)x.Simm)));
            case CMPLI: return x.Make(Format(COMPARE_UNSIGNED, BitHelper.CrField(d), _R(a), _Hex(x.Uimm)));
            case CMPI: return x.Make(Format(COMPARE_IMMEDIATE, BitHelper.CrField(d), _R(a), x.Simm));
            case ADDIC: return x.Make(Format(ADD_IMMEDIATE_CARRY, _R(d), _R(a), _Hex((uint)x.Simm)));
            case ADDIC_RECORD: return x.Make(Format(ADD_AND_RECORD, _R(a), _Hex((uint)x.Simm), _R(d), _Cr0(RESULT)));
            case ADDI: return _AddImmediate(x, (uint)x.Simm);
            case ADDIS: return _AddImmediate(x, BitHelper.HighHalf((uint)x.Simm));
            case BC: return _BranchConditional(x);
            case SC: return x.Make(SYSCALL);
            case BRANCH: return _Branch(x);
            case CR_GROUP: return _ConditionRegister(x);
            case RLWIMI:
            {
                var mask = BitHelper.RotateMask(x.C, x.Xo5);
                return x.Make(Format(INSERT_ROTATED, _R(d), b, _Hex(mask), _R(a),
                    _Hex(BitHelper.Invert(mask)), x.Rc ? _Cr0(RESULT) : string.Empty));
            }

            case RLWINM:
            {
                var mask = _Hex(BitHelper.RotateMask(x.C, x.Xo5));
                var rot = b == 0 ? _R(d) : Format(ROTATE, _R(d), b);
                return x.Rc
                    ? x.Make(Format(MASK_AND_RECORD, rot, mask, _R(a), _Cr0(RESULT)))
                    : x.Make(Format(ASSIGN_MASKED, _R(a), rot, mask));
            }

            case RLWNM:
            {
                var mask = _Hex(BitHelper.RotateMask(x.C, x.Xo5));
                return x.Make(Format(ROTATE_REGISTER, _R(d), _R(b), mask, _R(a), x.Rc ? _Cr0(RESULT) : string.Empty));
            }

            case ORI: return x.Make(Format(ASSIGN_OR, _R(a), _R(d), _Hex(x.Uimm)));
            case ORIS: return x.Make(Format(ASSIGN_OR, _R(a), _R(d), _Hex(BitHelper.HighHalf(x.Uimm))));
            case XORI: return x.Make(Format(ASSIGN_XOR, _R(a), _R(d), _Hex(x.Uimm)));
            case XORIS: return x.Make(Format(ASSIGN_XOR, _R(a), _R(d), _Hex(BitHelper.HighHalf(x.Uimm))));
            case ANDI_RECORD: return x.Make(Format(MASK_AND_RECORD, _R(d), _Hex(x.Uimm), _R(a), _Cr0(RESULT)));
            case ANDIS_RECORD: return x.Make(Format(MASK_AND_RECORD, _R(d), _Hex(BitHelper.HighHalf(x.Uimm)), _R(a), _Cr0(RESULT)));
            case INTEGER_GROUP: return _Integer(x);
            case >= LWZ and <= STFDU: return _LoadStoreD(x);
            case PSQ_L: case PSQ_LU: case PSQ_ST: case PSQ_STU: return _PairedLoadStore(x);
            case SINGLE_GROUP: return _SinglePrecision(x);
            case DOUBLE_GROUP: return _DoublePrecision(x);
            default: throw _No($"primary opcode {x.Op}");
        }
    }
}
