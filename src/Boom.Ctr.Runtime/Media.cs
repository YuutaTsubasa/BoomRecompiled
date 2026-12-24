using static BitHelper;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Boom.Ctr;

public static class Media
{
    private const int HALF_BITS = 16;
    private const int HALF_MASK = 0xFFFF;
    private const int BYTE_BITS = 8;
    private const int BYTE_MASK = 0xFF;
    private const int CLEAR = 0;
    private const int LOW = 0, HIGH = 1, NEXT_BYTE = 2, LAST_BYTE = 3;
    private const int ADD = 0, ADD_SUBTRACT = 1, SUBTRACT_ADD = 2;
    private const int HALF_SHIFT = 1;
    private const int SATURATE = 1;
    private const int SIGN_BOUNDARY = 128;
    private const int SIGNED_MAX = 127;
    private const int UNSIGNED_MAX = 255;
    private const int HALVE = 2;
    private const int BYTE_CARRY = 0x100;
    private const int HALF_CARRY = 0x10000;
    private const uint LOW_GE = 3u;
    private const uint HIGH_GE = 0xCu;
    private const int SUBTRACT = 3;
    private const int SIGN_POSITION = 31;
    private static uint _Lane16(uint v, int i) => Extract(v, i * HALF_BITS, HALF_MASK);
    private static uint _Lane8(uint v, int i) => Extract(v, i * BYTE_BITS, BYTE_MASK);

    private static int _ReadByte(uint value, int index, bool signed) =>
        signed ? (sbyte)_Lane8(value, index) : (int)_Lane8(value, index);

    private static int _SaturateByte(int value, bool signed) =>
        signed ? Math.Clamp(value, -SIGN_BOUNDARY, SIGNED_MAX) : Math.Clamp(value, CLEAR, UNSIGNED_MAX);

    private static uint _Parallel8(Cpu c, uint a, uint b, bool signed, bool sub, int kind)
    {
        uint result = CLEAR, ge = CLEAR;
        void Apply(int i)
        {
            var x = _ReadByte(a, i, signed);
            var y = _ReadByte(b, i, signed);
            var r = sub ? x - y : x + y;
            if (kind == SATURATE) r = _SaturateByte(r, signed);
            else if (kind == HALVE) r = ShiftRight(r, HALF_SHIFT);
            else if (r >= (signed || sub ? CLEAR : BYTE_CARRY)) ge = Combine(ge, Flag(i));
            result = Combine(result, ShiftLeft(Mask((uint)r, BYTE_MASK), i * BYTE_BITS));
        }

        Apply(LOW);
        Apply(HIGH);
        Apply(NEXT_BYTE);
        Apply(LAST_BYTE);
        if (kind == 0) c.GE = ge;
        return result;
    }

    private static uint _U16(Cpu c, uint a, uint b, int mode, int kind)
    {
        int A(int i) => (int)_Lane16(a, i);
        int B(int i) => (int)_Lane16(b, i);
        int r0, r1;
        switch (mode)
        {
            case ADD: r0 = A(LOW) + B(LOW); r1 = A(HIGH) + B(HIGH); break;
            case ADD_SUBTRACT: r0 = A(LOW) - B(HIGH); r1 = A(HIGH) + B(LOW); break;
            case SUBTRACT_ADD: r0 = A(LOW) + B(HIGH); r1 = A(HIGH) - B(LOW); break;
            default: r0 = A(LOW) - B(LOW); r1 = A(HIGH) - B(HIGH); break;
        }

        if (kind == 0)
        {
            bool G(int r, bool add) => add ? r >= HALF_CARRY : r >= 0;
            var add0 = mode is 0 or SUBTRACT_ADD; var add1 = mode is 0 or ADD_SUBTRACT;
            c.GE = Combine(G(r0, add0) ? LOW_GE : CLEAR, G(r1, add1) ? HIGH_GE : CLEAR);
            return Combine(Mask((uint)r0, HALF_MASK), ShiftLeft(Mask((uint)r1, HALF_MASK), HALF_BITS));
        }

        if (kind == SATURATE) { r0 = Math.Clamp(r0, CLEAR, HALF_MASK); r1 = Math.Clamp(r1, CLEAR, HALF_MASK); }
        else { r0 = ShiftRight(r0, HALF_SHIFT); r1 = ShiftRight(r1, HALF_SHIFT); }

        return Combine(Mask((uint)r0, HALF_MASK), ShiftLeft(Mask((uint)r1, HALF_MASK), HALF_BITS));
    }

    private static uint _S16(Cpu c, uint a, uint b, int mode, int kind)
    {
        int A(int i) => (short)_Lane16(a, i);
        int B(int i) => (short)_Lane16(b, i);
        int r0, r1;
        switch (mode)
        {
            case ADD: r0 = A(LOW) + B(LOW); r1 = A(HIGH) + B(HIGH); break;
            case ADD_SUBTRACT: r0 = A(LOW) - B(HIGH); r1 = A(HIGH) + B(LOW); break;
            case SUBTRACT_ADD: r0 = A(LOW) + B(HIGH); r1 = A(HIGH) - B(LOW); break;
            default: r0 = A(LOW) - B(LOW); r1 = A(HIGH) - B(HIGH); break;
        }

        if (kind == 0) c.GE = Combine(r0 >= 0 ? LOW_GE : CLEAR, r1 >= 0 ? HIGH_GE : CLEAR);
        else if (kind == SATURATE) { r0 = Math.Clamp(r0, short.MinValue, short.MaxValue); r1 = Math.Clamp(r1, short.MinValue, short.MaxValue); }
        else { r0 = ShiftRight(r0, HALF_SHIFT); r1 = ShiftRight(r1, HALF_SHIFT); }

        return Combine(Mask((uint)r0, HALF_MASK), ShiftLeft(Mask((uint)r1, HALF_MASK), HALF_BITS));
    }

    public static uint SAdd16(Cpu c, uint a, uint b) => _S16(c, a, b, ADD, CLEAR);
    public static uint SAsx(Cpu c, uint a, uint b) => _S16(c, a, b, ADD_SUBTRACT, CLEAR);
    public static uint SSax(Cpu c, uint a, uint b) => _S16(c, a, b, SUBTRACT_ADD, CLEAR);
    public static uint SSub16(Cpu c, uint a, uint b) => _S16(c, a, b, SUBTRACT, CLEAR);
    public static uint QAdd16(Cpu c, uint a, uint b) => _S16(c, a, b, ADD, SATURATE);
    public static uint QAsx(Cpu c, uint a, uint b) => _S16(c, a, b, ADD_SUBTRACT, SATURATE);
    public static uint QSax(Cpu c, uint a, uint b) => _S16(c, a, b, SUBTRACT_ADD, SATURATE);
    public static uint QSub16(Cpu c, uint a, uint b) => _S16(c, a, b, SUBTRACT, SATURATE);
    public static uint SHAdd16(Cpu c, uint a, uint b) => _S16(c, a, b, ADD, HALVE);
    public static uint SHAsx(Cpu c, uint a, uint b) => _S16(c, a, b, ADD_SUBTRACT, HALVE);
    public static uint SHSax(Cpu c, uint a, uint b) => _S16(c, a, b, SUBTRACT_ADD, HALVE);
    public static uint SHSub16(Cpu c, uint a, uint b) => _S16(c, a, b, SUBTRACT, HALVE);
    public static uint UAdd16(Cpu c, uint a, uint b) => _U16(c, a, b, ADD, CLEAR);
    public static uint UAsx(Cpu c, uint a, uint b) => _U16(c, a, b, ADD_SUBTRACT, CLEAR);
    public static uint USax(Cpu c, uint a, uint b) => _U16(c, a, b, SUBTRACT_ADD, CLEAR);
    public static uint USub16(Cpu c, uint a, uint b) => _U16(c, a, b, SUBTRACT, CLEAR);
    public static uint UQAdd16(Cpu c, uint a, uint b) => _U16(c, a, b, ADD, SATURATE);
    public static uint UQAsx(Cpu c, uint a, uint b) => _U16(c, a, b, ADD_SUBTRACT, SATURATE);
    public static uint UQSax(Cpu c, uint a, uint b) => _U16(c, a, b, SUBTRACT_ADD, SATURATE);
    public static uint UQSub16(Cpu c, uint a, uint b) => _U16(c, a, b, SUBTRACT, SATURATE);
    public static uint UHAdd16(Cpu c, uint a, uint b) => _U16(c, a, b, ADD, HALVE);
    public static uint UHAsx(Cpu c, uint a, uint b) => _U16(c, a, b, ADD_SUBTRACT, HALVE);
    public static uint UHSax(Cpu c, uint a, uint b) => _U16(c, a, b, SUBTRACT_ADD, HALVE);
    public static uint UHSub16(Cpu c, uint a, uint b) => _U16(c, a, b, SUBTRACT, HALVE);
    public static uint SAdd8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, true, false, CLEAR);
    public static uint SSub8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, true, true, CLEAR);
    public static uint QAdd8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, true, false, SATURATE);
    public static uint QSub8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, true, true, SATURATE);
    public static uint SHAdd8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, true, false, HALVE);
    public static uint SHSub8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, true, true, HALVE);
    public static uint UAdd8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, false, false, CLEAR);
    public static uint USub8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, false, true, CLEAR);
    public static uint UQAdd8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, false, false, SATURATE);
    public static uint UQSub8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, false, true, SATURATE);
    public static uint UHAdd8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, false, false, HALVE);
    public static uint UHSub8(Cpu c, uint a, uint b) => _Parallel8(c, a, b, false, true, HALVE);

    public static uint Sel(Cpu c, uint a, uint b)
    {
        uint Pick(int i) => ShiftLeft(HasAny(c.GE, Flag(i)) ? _Lane8(a, i) : _Lane8(b, i), i * BYTE_BITS);
        return Combine(Combine(Pick(LOW), Pick(HIGH)), Combine(Pick(NEXT_BYTE), Pick(LAST_BYTE)));
    }

    public static uint Ssat(Cpu c, int v, int bits)
    {
        var max = SignedFlag(bits - 1) - 1; var min = -SignedFlag(bits - 1);
        if (v > max) { c.Q = true; return (uint)max; }

        if (v < min) { c.Q = true; return (uint)min; }

        return (uint)v;
    }

    public static uint Usat(Cpu c, int v, int bits)
    {
        var max = bits >= SIGN_POSITION ? int.MaxValue : SignedFlag(bits) - 1;
        if (v > max) { c.Q = true; return (uint)max; }

        if (v < 0) { c.Q = true; return CLEAR; }

        return (uint)v;
    }

    public static uint Ssat16(Cpu c, uint v, int bits) =>
        Combine(Mask(Ssat(c, (short)_Lane16(v, LOW), bits), HALF_MASK), ShiftLeft(Mask(Ssat(c, (short)_Lane16(v, HIGH), bits), HALF_MASK), HALF_BITS));

    public static uint Usat16(Cpu c, uint v, int bits) =>
        Combine(Mask(Usat(c, (short)_Lane16(v, LOW), bits), HALF_MASK), ShiftLeft(Mask(Usat(c, (short)_Lane16(v, HIGH), bits), HALF_MASK), HALF_BITS));

    public static uint Sxtb16(uint v, uint add) =>
        Combine(Mask((uint)((short)_Lane16(add, LOW) + (sbyte)_Lane8(v, LOW)), HALF_MASK), ShiftLeft(Mask((uint)((short)_Lane16(add, HIGH) + (sbyte)_Lane8(v, NEXT_BYTE)), HALF_MASK), HALF_BITS));

    public static uint Uxtb16(uint v, uint add) =>
        Combine(Mask(_Lane16(add, LOW) + _Lane8(v, LOW), HALF_MASK), ShiftLeft(Mask(_Lane16(add, HIGH) + _Lane8(v, NEXT_BYTE), HALF_MASK), HALF_BITS));

    public static uint DualMultiply(Cpu c, uint m, uint s, bool swap, bool subtract, uint acc)
    {
        if (swap) s = uint.RotateRight(s, HALF_BITS);
        long p0 = (short)_Lane16(m, LOW) * (short)_Lane16(s, LOW);
        long p1 = (short)_Lane16(m, HIGH) * (short)_Lane16(s, HIGH);
        var r = (subtract ? p0 - p1 : p0 + p1) + (int)acc;
        if (r > int.MaxValue || r < int.MinValue) c.Q = true;
        return (uint)r;
    }

    public static long DualMultiply64(uint m, uint s, bool swap, bool subtract)
    {
        if (swap) s = uint.RotateRight(s, HALF_BITS);
        long p0 = (short)_Lane16(m, LOW) * (short)_Lane16(s, LOW);
        long p1 = (short)_Lane16(m, HIGH) * (short)_Lane16(s, HIGH);
        return subtract ? p0 - p1 : p0 + p1;
    }

    public static uint Usad8(uint a, uint b)
    {
        uint Difference(int i) => (uint)Math.Abs((int)_Lane8(a, i) - (int)_Lane8(b, i));
        return Difference(LOW) + Difference(HIGH) + Difference(NEXT_BYTE) + Difference(LAST_BYTE);
    }
}
