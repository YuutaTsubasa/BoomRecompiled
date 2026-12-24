using static Boom.Arm.ArmFields;
using static System.String;

namespace Boom.Arm;

internal static class Emit
{
    private const string HEX_WORD = "0x{0:X}u";
    private const string BAD_REGISTER = "PC is not assignable";
    private const string REGISTER = "c.R{0}";
    private const string ZERO_SET = "c.Z";
    private const string ZERO_CLEAR = "!c.Z";
    private const string CARRY_SET = "c.C";
    private const string CARRY_CLEAR = "!c.C";
    private const string NEGATIVE = "c.N";
    private const string POSITIVE = "!c.N";
    private const string OVERFLOW = "c.V";
    private const string NO_OVERFLOW = "!c.V";
    private const string HIGHER = "(c.C && !c.Z)";
    private const string LOWER_SAME = "(!c.C || c.Z)";
    private const string GREATER_EQUAL = "(c.N == c.V)";
    private const string LESS = "(c.N != c.V)";
    private const string GREATER = "(!c.Z && c.N == c.V)";
    private const string LESS_EQUAL = "(c.Z || c.N != c.V)";
    private const string TRUE = "true";
    private const string FLAGS = "c.N = (int){0} < 0; c.Z = {1} == 0u;";
    private const string LEFT = "({0} << {1})";
    private const string SHIFT_CARRY = "((({0}) >> {1}) & 1u) != 0";
    private const string ZERO_WORD = "0u";
    private const string SIGN_SET = "({0} >> 31) != 0";
    private const string RIGHT = "({0} >> {1})";
    private const string SIGN_FILL = "(uint)((int){0} >> 31)";
    private const string RIGHT_SIGNED = "(uint)((int){0} >> {1})";
    private const string ROTATE_CARRY = "(({0} >> 1) | (c.C ? 0x80000000u : 0u))";
    private const string LOW_SET = "({0} & 1u) != 0";
    private const string ROTATE = "uint.RotateRight({0}, {1})";
    private const string SEPARATOR = ",";
    private const string STACK = "sp";
    private const string LINK = "lr";
    private const string PROGRAM_COUNTER = "pc";
    private const string REGISTER_NAME = "r{0}";

    private const int EQ = 0;
    private const int NE = 1;
    private const int CS = 2;
    private const int CC = 3;
    private const int MI = 4;
    private const int PL = 5;
    private const int VS = 6;
    private const int VC = 7;
    private const int HI = 8;
    private const int LS = 9;
    private const int GE = 10;
    private const int LT = 11;
    private const int GT = 12;
    private const int LE = 13;

    public static string Hex(uint v) => Format(HEX_WORD, v);

    public static string Reg(int n) => n switch
    {
        PC => throw new InvalidOperationException(BAD_REGISTER),
        _ => Format(REGISTER, n),
    };

    public static string Read(int n, uint pcValue) => n == PC ? Hex(pcValue) : Format(REGISTER, n);

    public static string Cond(int cond) => cond switch
    {
        EQ => ZERO_SET,
        NE => ZERO_CLEAR,
        CS => CARRY_SET,
        CC => CARRY_CLEAR,
        MI => NEGATIVE,
        PL => POSITIVE,
        VS => OVERFLOW,
        VC => NO_OVERFLOW,
        HI => HIGHER,
        LS => LOWER_SAME,
        GE => GREATER_EQUAL,
        LT => LESS,
        GT => GREATER,
        LE => LESS_EQUAL,
        _ => TRUE,
    };

    public static string SetNZ(string r) => Format(FLAGS, r, r);

    public static (string Value, string Carry) ShiftImm(int type, int amount, string v)
    {
        switch (type)
        {
            case LSL:
                return amount == 0 ? (v, CARRY_SET) : (Format(LEFT, v, amount), Format(SHIFT_CARRY, v, WORD_BITS - amount));
            case LSR:
                return amount == 0 ? (ZERO_WORD, Format(SIGN_SET, v)) : (Format(RIGHT, v, amount), Format(SHIFT_CARRY, v, amount - 1));
            case ASR:
                return amount == 0
                    ? (Format(SIGN_FILL, v), Format(SIGN_SET, v))
                    : (Format(RIGHT_SIGNED, v, amount), Format(SHIFT_CARRY, v, amount - 1));
            default:
                return amount == 0
                    ? (Format(ROTATE_CARRY, v), Format(LOW_SET, v))
                    : (Format(ROTATE, v, amount), Format(SHIFT_CARRY, v, amount - 1));
        }
    }

    public static string RegList(int list) =>
        string.Join(SEPARATOR, Registers(list, REGISTER_COUNT).Select(i => i switch { SP => STACK, LR => LINK, PC => PROGRAM_COUNTER, _ => Format(REGISTER_NAME, i) }));
}
