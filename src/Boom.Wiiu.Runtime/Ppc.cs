using static BitHelper;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;

namespace Boom.Wiiu;

public static class Ppc
{
    private const ulong MIN_SINGLE_NORMAL = 0x3810000000000000UL, ABOVE_SINGLE_RANGE = 0x47F0000000000000UL;
    private const ulong EXTRA_FRACTION_BITS = 0x1FFFFFFFUL;
    private const int FIELD_BITS = 4, FIRST_FIELD = 28, FIELD_BITS_MASK = 0xF;
    private const uint OVERFLOW = 1u;
    private const ulong NO_FIELDS = 0;
    private const int FP_RESULT = 12, FP_STATUS_FIELD = 1, WORD_BITS = 32, SIGN_BIT = 31;
    private const int ROUNDING_MODE = 3, TRUNCATE = 1, ROUND_UP = 2, TRAP_EQUAL = 4;
    private const int SIGNED_GREATER = 8, SIGNED_LESS = 16, UNSIGNED_GREATER = 1, UNSIGNED_LESS = 2;
    private const uint FIELD_MASK = 0xFu, GREATER = 4u, EQUAL = 2u, LESS = 8u;
    private const uint REMAINING_FIELDS = 0x0FFFFFFFu, CLEAR = 0u, UNORDERED = 1u;
    private const uint SIGN_MASK = 0x80000000u, XER_CARRY = 0x20000000u, XER_OVERFLOW = 0x40000000u;
    private const uint SUMMARY_OVERFLOW = 0x80000000u;
    private const ulong FP_RESULT_MASK = 0xF000UL, INTEGER_RESULT_TAG = 0xFFF8000000000000UL;
    private const ulong FP_FIELD_MASK = 0xFUL;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double FusedMultiplyAdd(double left, double right, double addend)
    {
        if (!X86Base.IsSupported || Fma.IsSupported)
            return Math.FusedMultiplyAdd(left, right, addend);

        return _IsNormalSingleOrZero(left) && _IsNormalSingleOrZero(right) && double.IsFinite(addend)
            ? left * right + addend
            : Math.FusedMultiplyAdd(left, right, addend);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool _IsNormalSingleOrZero(double value)
    {
        var bits = BitConverter.DoubleToUInt64Bits(Math.Abs(value));
        return bits == 0 ||
            bits is >= MIN_SINGLE_NORMAL and < ABOVE_SINGLE_RANGE && Mask(bits, EXTRA_FRACTION_BITS) == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SetCrField(Cpu c, int field, uint value)
    {
        var shift = FIRST_FIELD - field * FIELD_BITS;
        c.cr = Combine(Without(c.cr, ShiftLeft(FIELD_MASK, shift)), ShiftLeft(Mask(value, FIELD_BITS_MASK), shift));
    }

    public static uint GetCrField(Cpu c, int field) => Extract(c.cr, FIRST_FIELD - field * FIELD_BITS, FIELD_BITS_MASK);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Cr0(Cpu c, uint r)
    {
        var v = _Compare((int)r);
        if (c.so) v = Combine(v, OVERFLOW);
        c.cr = Combine(Mask(c.cr, REMAINING_FIELDS), ShiftLeft(v, FIRST_FIELD));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CmpS(Cpu c, int field, int a, int b) =>
        SetCrField(c, field, Combine(_Compare(a.CompareTo(b)), c.so ? OVERFLOW : CLEAR));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CmpU(Cpu c, int field, uint a, uint b)
    {
        MenuStartup.WaitIfParked();
        if (OperatingSystem.IsLinux() && c.WorkerPoll is { } poll)
            c.WorkerPoll = poll.Compare(c.lr, a == b, Thread.Sleep);

        SetCrField(c, field, Combine(_Compare(a.CompareTo(b)), c.so ? OVERFLOW : CLEAR));
    }

    private static uint _Compare(int comparison)
    {
        if (comparison < 0) return LESS;

        return comparison > 0 ? GREATER : EQUAL;
    }

    public static void FCmp(Cpu c, int field, double a, double b)
    {
        var v = double.IsNaN(a) || double.IsNaN(b) ? UNORDERED : _Compare(a.CompareTo(b));
        SetCrField(c, field, v);
        c.fpscr = Combine(Without(c.fpscr, FP_RESULT_MASK), ShiftLeft((ulong)v, FP_RESULT));
    }

    public static void Cr1(Cpu c) => SetCrField(c, FP_STATUS_FIELD, Mask((uint)ShiftRight(c.fpscr, FIRST_FIELD), FIELD_BITS_MASK));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Adc(Cpu c, uint a, uint b, uint carryIn)
    {
        var sum = (ulong)a + b + carryIn;
        c.ca = ShiftRight(sum, WORD_BITS) != 0;
        return (uint)sum;
    }

    public static uint Sraw(Cpu c, uint v, int n)
    {
        if (n >= WORD_BITS)
        {
            c.ca = (int)v < 0;
            return (uint)ShiftRight((int)v, SIGN_BIT);
        }

        c.ca = (int)v < 0 && n > 0 && HasAny(v, Flag(n) - 1);
        return (uint)ShiftRight((int)v, n);
    }

    public static uint Divw(uint a, uint b)
    {
        if (b == 0) return (int)a < 0 ? uint.MaxValue : CLEAR;

        if (a == SIGN_MASK && b == uint.MaxValue) return uint.MaxValue;

        return (uint)((int)a / (int)b);
    }

    public static double Fctiw(Cpu c, double v, bool toZero)
    {
        int r;
        if (double.IsNaN(v)) r = int.MinValue;
        else if (v >= int.MaxValue) r = int.MaxValue;
        else if (v <= int.MinValue) r = int.MinValue;
        else
        {
            var mode = toZero ? TRUNCATE : (int)Mask(c.fpscr, ROUNDING_MODE);
            r = mode switch
            {
                0 => (int)Math.Round(v, MidpointRounding.ToEven),
                TRUNCATE => (int)Math.Truncate(v),
                ROUND_UP => (int)Math.Ceiling(v),
                _ => (int)Math.Floor(v),
            };
        }

        return BitConverter.UInt64BitsToDouble(Combine(INTEGER_RESULT_TAG, (uint)r));
    }

    private static ulong _FpMask(uint fields)
    {
        const uint lowestField = 1;
        const int lowestShift = 1;
        if (fields == 0) return NO_FIELDS;

        var current = HasAny(fields, lowestField) ? FP_FIELD_MASK : NO_FIELDS;
        return Combine(current, ShiftLeft(_FpMask(ShiftRight(fields, lowestShift)), FIELD_BITS));
    }

    public static void Mtfsf(Cpu c, uint fm, double v)
    {
        const uint fieldMask = 0xff;
        var bits = Mask(BitConverter.DoubleToUInt64Bits(v), uint.MaxValue);
        var mask = _FpMask(Mask(fm, fieldMask));
        c.fpscr = Combine(Without(c.fpscr, mask), Mask(bits, mask));
    }

    public static void Mtfsfi(Cpu c, int field, uint imm)
    {
        var shift = FIRST_FIELD - field * FIELD_BITS;
        c.fpscr = Combine(Without(c.fpscr, ShiftLeft(FP_FIELD_MASK, shift)), ShiftLeft((ulong)imm, shift));
    }

    public static uint ReadXer(Cpu c) => Combine(Combine(c.so ? SUMMARY_OVERFLOW : CLEAR, c.ov ? XER_OVERFLOW : CLEAR), c.ca ? XER_CARRY : CLEAR);

    public static void WriteXer(Cpu c, uint v)
    {
        c.so = HasAny(v, SUMMARY_OVERFLOW);
        c.ov = HasAny(v, XER_OVERFLOW);
        c.ca = HasAny(v, XER_CARRY);
    }

    public static void Mcrxr(Cpu c, int field)
    {
        SetCrField(c, field, ShiftRight(ReadXer(c), FIRST_FIELD));
        c.so = c.ov = c.ca = false;
    }

    public static void Trap(Cpu c, int to, int a, int b, uint address)
    {
        var hit = (HasAny(to, SIGNED_LESS) && a < b) || (HasAny(to, SIGNED_GREATER) && a > b) || (HasAny(to, TRAP_EQUAL) && a == b)
                  || (HasAny(to, UNSIGNED_LESS) && (uint)a < (uint)b) || (HasAny(to, UNSIGNED_GREATER) && (uint)a > (uint)b);
        if (hit) throw new GuestException($"trap at 0x{address:X8} (tw {to})", c);
    }
}

public static class Ps
{
    private const int SCALE_RANGE = 64, SCALE_SIGN = 32, TYPE_MASK = 7, LOAD_TYPE = 16;
    private const int SCALE_MASK = 0x3F, LOAD_SCALE = 24, BYTE_SIZE = 1, UNSIGNED_BYTE = 4;
    private const int SHORT_SIZE = 2, UNSIGNED_SHORT = 5, SIGNED_BYTE = 6, SIGNED_SHORT = 7;
    private const int FLOAT_SIZE = 4, STORE_SCALE = 8;
    private const double UNIT = 1.0;

    private static double _Scale(int scale6) => Math.ScaleB(UNIT, scale6 >= SCALE_SIGN ? scale6 - SCALE_RANGE : scale6);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Load(Cpu c, uint ea, bool single, int gqrIndex, out double v0, out double v1)
    {
        var gqr = c.gqr[gqrIndex];
        var type = (int)Extract(gqr, LOAD_TYPE, TYPE_MASK);
        if (type < UNSIGNED_BYTE)
        {
            v0 = M.RF32(ea);
            v1 = single ? UNIT : M.RF32(ea + FLOAT_SIZE);
            return;
        }

        _LoadQuantized(gqr, type, ea, single, out v0, out v1);
    }

    private static void _LoadQuantized(uint gqr, int type, uint ea, bool single, out double v0, out double v1)
    {
        var scale = (int)Extract(gqr, LOAD_SCALE, SCALE_MASK);
        var factor = UNIT / _Scale(scale);
        double One(uint a, out uint size)
        {
            switch (type)
            {
                case UNSIGNED_BYTE: size = BYTE_SIZE; return M.R8(a) * factor;
                case UNSIGNED_SHORT: size = SHORT_SIZE; return M.R16(a) * factor;
                case SIGNED_BYTE: size = BYTE_SIZE; return (sbyte)M.R8(a) * factor;
                case SIGNED_SHORT: size = SHORT_SIZE; return (short)M.R16(a) * factor;
                default: size = FLOAT_SIZE; return M.RF32(a);
            }
        }

        v0 = One(ea, out var step);
        v1 = single ? UNIT : One(ea + step, out _);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store(Cpu c, uint ea, bool single, int gqrIndex, double v0, double v1)
    {
        var gqr = c.gqr[gqrIndex];
        var type = (int)Mask(gqr, TYPE_MASK);
        if (type < UNSIGNED_BYTE)
        {
            M.WF32D(ea, v0);
            if (!single) M.WF32D(ea + FLOAT_SIZE, v1);
            return;
        }

        _StoreQuantized(gqr, type, ea, single, v0, v1);
    }

    private static void _StoreQuantized(uint gqr, int type, uint ea, bool single, double v0, double v1)
    {
        var scale = (int)Extract(gqr, STORE_SCALE, SCALE_MASK);
        var factor = _Scale(scale);
        uint One(uint a, double v)
        {
            switch (type)
            {
                case UNSIGNED_BYTE: M.W8(a, (byte)Math.Clamp(Math.Truncate(v * factor), byte.MinValue, byte.MaxValue)); return BYTE_SIZE;
                case UNSIGNED_SHORT: M.W16(a, (ushort)Math.Clamp(Math.Truncate(v * factor), ushort.MinValue, ushort.MaxValue)); return SHORT_SIZE;
                case SIGNED_BYTE: M.W8(a, (byte)(sbyte)Math.Clamp(Math.Truncate(v * factor), sbyte.MinValue, sbyte.MaxValue)); return BYTE_SIZE;
                case SIGNED_SHORT: M.W16(a, (ushort)(short)Math.Clamp(Math.Truncate(v * factor), short.MinValue, short.MaxValue)); return SHORT_SIZE;
                default: M.WF32D(a, v); return FLOAT_SIZE;
            }
        }

        var step = One(ea, v0);
        if (single) return;

        One(ea + step, v1);
    }
}

public sealed class GuestException(string message, Cpu? cpu = null) : Exception(message)
{
    public Cpu? Cpu { get; } = cpu;
}
