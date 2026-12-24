using static BitHelper;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Boom.Ctr;

public static class Vfp
{
    private const uint LESS = 0x8u;
    private const uint EQUAL = 0x6u;
    private const uint GREATER = 0x2u;
    private const uint UNORDERED = 0x3u;
    private const uint CONTROL_MASK = 0x0FFFFFFFu;
    private const int FLAGS_SHIFT = 28;
    private const int NEGATIVE = 8;
    private const int ZERO_FLAG = 4;
    private const int CARRY = 2;
    private const int OVERFLOW = 1;
    private const int VECTOR_MASK = 0x370000;
    private const int TRACE_LIMIT = 5;
    private const int LENGTH_SHIFT = 16;
    private const int LENGTH_MASK = 7;
    private const int STRIDE_SHIFT = 20;
    private const int STRIDE_MASK = 3;
    private const string VECTOR_WRITE_TRACE = "[vfp] FPSCR 0x{0:X8} (vector length {1}, stride {2}) at lr 0x{3:X8}";
    private const uint FPSID = 0x410120B4u;
    private const uint FPEXC_ENABLE = 0x40000000u;
    private const int EMPTY = 0;
    private const int ROUNDING_SHIFT = 22;
    public static void Compare(Cpu c, float a, float b) => _Set(c, a < b, a == b, a > b);
    public static void Compare(Cpu c, double a, double b) => _Set(c, a < b, a == b, a > b);

    private static void _Set(Cpu c, bool lt, bool eq, bool gt)
    {
        uint nzcv = lt

            ? LESS

            : eq

                ? EQUAL

                : gt

                    ? GREATER

                    : UNORDERED;
        c.Fpscr = Combine(Mask(c.Fpscr, CONTROL_MASK), ShiftLeft(nzcv, FLAGS_SHIFT));
    }

    public static void FlagsToApsr(Cpu c)
    {
        var f = ShiftRight(c.Fpscr, FLAGS_SHIFT);
        c.N = HasAny(f, NEGATIVE); c.Z = HasAny(f, ZERO_FLAG); c.C = HasAny(f, CARRY); c.V = HasAny(f, OVERFLOW);
    }

    public static void WriteFpscr(Cpu c, uint v)
    {
        if (HasAny(v, VECTOR_MASK) && Interlocked.Increment(ref _vectorWrites) <= TRACE_LIMIT) Runtime.Log(string.Format(VECTOR_WRITE_TRACE, v, Extract(v, LENGTH_SHIFT, LENGTH_MASK) + 1, Extract(v, STRIDE_SHIFT, STRIDE_MASK) + 1, c.R14));
        c.Fpscr = v;
    }

    private static int _vectorWrites;

    public static int VectorLength(Cpu c) => (int)Extract(c.Fpscr, LENGTH_SHIFT, LENGTH_MASK) + 1;

    public static int VectorStride(Cpu c) => Extract(c.Fpscr, STRIDE_SHIFT, STRIDE_MASK) == STRIDE_MASK ? CARRY : OVERFLOW;
    public static uint ReadSystem(Cpu c, int reg) => reg switch { 0 => FPSID, NEGATIVE => FPEXC_ENABLE, _ => EMPTY };
    public static void WriteSystem(Cpu c, int reg, uint v) { }

    private static double _Round(Cpu c, double v, bool toZero) =>
        toZero ? Math.Truncate(v) : Extract(c.Fpscr, ROUNDING_SHIFT, STRIDE_MASK) switch
        {
            0 => Math.Round(v, MidpointRounding.ToEven),
            OVERFLOW => Math.Ceiling(v),
            CARRY => Math.Floor(v),
            _ => Math.Truncate(v),
        };

    public static uint ToInt(Cpu c, double v, bool toZero)
    {
        if (double.IsNaN(v)) return EMPTY;

        var r = _Round(c, v, toZero);
        return r >= int.MaxValue

            ? int.MaxValue

            : r <= int.MinValue

                ? unchecked((uint)int.MinValue)

                : (uint)(int)r;
    }

    public static uint ToUInt(Cpu c, double v, bool toZero)
    {
        if (double.IsNaN(v)) return EMPTY;

        var r = _Round(c, v, toZero);
        return r >= uint.MaxValue

            ? uint.MaxValue

            : r <= 0

                ? EMPTY

                : (uint)r;
    }
}
