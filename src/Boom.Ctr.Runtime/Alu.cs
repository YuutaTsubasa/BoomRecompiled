using static BitHelper;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Boom.Ctr;

public static class Alu
{
    private const uint SIGN_BIT = 0x80000000u;
    private const uint CARRY_IN = 1u;
    private const uint NO_CARRY = 0u;
    private const int WORD_BITS = 32;
    private const int CLEAR = 0;
    private const int FLAG_VALUE = 1;
    private const int TOP_BIT = 31;
    private const int LOGICAL_LEFT = 0, LOGICAL_RIGHT = 1;
    private const int ARITHMETIC_RIGHT = 2;
    private const uint ZERO_FLAG = 0x40000000u;
    private const uint CARRY_FLAG = 0x20000000u;
    private const uint OVERFLOW_FLAG = 0x10000000u;
    private const uint SATURATION_FLAG = 0x08000000u;
    private const int GE_SHIFT = 16;
    private const uint USER_MODE = 0x10u;
    private const int FLAGS_MASK = 8;
    private const int STATUS_MASK = 4;
    private const int GE_MASK = 0xF;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Add(Cpu c, uint a, uint b)
    {
        var r = a + b;
        c.N = (int)r < 0; c.Z = r == 0; c.C = r < a; c.V = HasAny(Mask(Xor(a, r), Xor(b, r)), SIGN_BIT);
        return r;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Sub(Cpu c, uint a, uint b)
    {
        var r = a - b;
        c.N = (int)r < 0; c.Z = r == 0; c.C = a >= b; c.V = HasAny(Mask(Xor(a, b), Xor(a, r)), SIGN_BIT);
        return r;
    }

    public static uint Adc(Cpu c, uint a, uint b)
    {
        var wide = (ulong)a + b + (c.C ? CARRY_IN : NO_CARRY);
        var r = (uint)wide;
        c.N = (int)r < 0; c.Z = r == 0; c.C = ShiftRight(wide, WORD_BITS) != 0; c.V = HasAny(Mask(Xor(a, r), Xor(b, r)), SIGN_BIT);
        return r;
    }

    public static uint Sbc(Cpu c, uint a, uint b)
    {
        var borrow = c.C ? NO_CARRY : CARRY_IN;
        var r = a - b - borrow;
        c.N = (int)r < 0; c.Z = r == 0; c.C = (ulong)a >= (ulong)b + borrow; c.V = HasAny(Mask(Xor(a, b), Xor(a, r)), SIGN_BIT);
        return r;
    }

    public static uint Shift(int type, uint v, int amount, bool carryIn, out bool carry)
    {
        carry = carryIn;
        if (amount == 0) return v;

        switch (type)
        {
            case LOGICAL_LEFT:
                if (amount < WORD_BITS) { carry = Extract(v, WORD_BITS - amount, FLAG_VALUE) != 0; return ShiftLeft(v, amount); }

                carry = amount == WORD_BITS && HasAny(v, FLAG_VALUE); return CLEAR;
            case LOGICAL_RIGHT:
                if (amount < WORD_BITS) { carry = Extract(v, amount - 1, FLAG_VALUE) != 0; return ShiftRight(v, amount); }

                carry = amount == WORD_BITS && ShiftRight(v, TOP_BIT) != 0; return CLEAR;
            case ARITHMETIC_RIGHT:
                if (amount < WORD_BITS) { carry = Extract(v, amount - 1, FLAG_VALUE) != 0; return (uint)ShiftRight((int)v, amount); }

                carry = ShiftRight(v, TOP_BIT) != 0; return (uint)ShiftRight((int)v, TOP_BIT);
            default:
                var n = Mask(amount, TOP_BIT);
                var r = n == 0 ? v : uint.RotateRight(v, n);
                carry = ShiftRight(r, TOP_BIT) != 0;
                return r;
        }
    }

    public static uint QAdd(Cpu c, uint a, uint b)
    {
        var r = (long)(int)a + (int)b;
        if (r > int.MaxValue) { c.Q = true; return int.MaxValue; }

        if (r < int.MinValue) { c.Q = true; return unchecked((uint)int.MinValue); }

        return (uint)(int)r;
    }

    public static uint QSub(Cpu c, uint a, uint b)
    {
        var r = (long)(int)a - (int)b;
        if (r > int.MaxValue) { c.Q = true; return int.MaxValue; }

        if (r < int.MinValue) { c.Q = true; return unchecked((uint)int.MinValue); }

        return (uint)(int)r;
    }

    public static uint AddQFlag(Cpu c, uint a, uint b)
    {
        var r = a + b;
        if (HasAny(Mask(Xor(a, r), Xor(b, r)), SIGN_BIT)) c.Q = true;
        return r;
    }

    public static uint ReadCpsr(Cpu c) =>
        Combine(Combine(Combine(Combine(Combine(Combine(c.N ? SIGN_BIT : CLEAR, c.Z ? ZERO_FLAG : CLEAR), c.C ? CARRY_FLAG : CLEAR), c.V ? OVERFLOW_FLAG : CLEAR), c.Q ? SATURATION_FLAG : CLEAR), ShiftLeft(c.GE, GE_SHIFT)), USER_MODE);

    public static void WriteCpsr(Cpu c, uint v, int mask)
    {
        if (HasAny(mask, FLAGS_MASK))
        {
            c.N = HasAny(v, SIGN_BIT); c.Z = HasAny(v, ZERO_FLAG); c.C = HasAny(v, CARRY_FLAG);
            c.V = HasAny(v, OVERFLOW_FLAG); c.Q = HasAny(v, SATURATION_FLAG);
        }

        if (!HasAny(mask, STATUS_MASK)) return;

        c.GE = Extract(v, GE_SHIFT, GE_MASK);
    }
}
