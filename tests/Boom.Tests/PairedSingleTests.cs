using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PairedSingleTests
{
    private const uint PAGE = 0x17000000, LENGTH = 0x10000, ADDRESS = PAGE + 1, NEXT = ADDRESS + sizeof(float);
    private const uint NONZERO_SCALES = 0x21001F00, LOAD_SHORT = 0x01070000, STORE_SHORT = 0x00000107;
    private const uint SIGN_BIT = 0x80000000, NAN = 0x7F800123, MIN_SUBNORMAL = 1, NEGATIVE_NORMAL = 0xC0100000;
    private const uint PACKED = 0xFFFC0006;
    private const int REGISTER = 2;
    private const double UNIT = 1, FIRST = -2, SECOND = 3;

    private const int FIRST_EXPONENT = 0, EXPONENT_COUNT = 256, DOUBLE_EXPONENTS = 2048;
    private const uint EXPONENT_STEP = 0x00800000, MAX_FRACTION = 0x007FFFFF, QUIET_BIT = 0x00400000;
    private const ulong DOUBLE_SIGN = 0x8000000000000000UL, DOUBLE_STEP = 0x0010000000000000UL;
    private const ulong LAST_DROPPED_BIT = 0x10000000UL, MAX_DOUBLE_FRACTION = DOUBLE_STEP - 1;
    private const ulong MIN_SUBNORMAL_BITS = 0x36A0000000000000UL, MIN_NORMAL_BITS = 0x3810000000000000UL;
    private const ulong TOP_BITS = 0xC0000000, LOW_BITS = 0x3FFFFFFF;
    private const int WORD_BITS = 32, FRACTION_SHIFT = 29;

    private static readonly uint[] SIGNS = [0, SIGN_BIT];
    private static readonly uint[] FRACTIONS = [0, MIN_SUBNORMAL, QUIET_BIT, MAX_FRACTION];
    private static readonly ulong[] DOUBLE_SIGNS = [0, DOUBLE_SIGN];
    private static readonly ulong[] DOUBLE_FRACTIONS = [0, 1, LAST_DROPPED_BIT, MAX_DOUBLE_FRACTION];

    private static uint _ExpectedStore(ulong bits)
    {
        var magnitude = BitHelper.Without(bits, DOUBLE_SIGN);
        if (magnitude is >= MIN_SUBNORMAL_BITS and < MIN_NORMAL_BITS)
        {
            var units = BitConverter.UInt64BitsToDouble(magnitude) / BitConverter.UInt64BitsToDouble(MIN_SUBNORMAL_BITS);
            return (uint)BitHelper.Extract(bits, WORD_BITS, SIGN_BIT) + (uint)units;
        }

        return (uint)(BitHelper.Extract(bits, WORD_BITS, TOP_BITS) + BitHelper.Extract(bits, FRACTION_SHIFT, LOW_BITS));
    }

    internal static void SingleLoadBits()
    {
        M.Initialize();
        M.Map(PAGE, LENGTH);
        var patterns = from sign in SIGNS
                       from exponent in Enumerable.Range(FIRST_EXPONENT, EXPONENT_COUNT)
                       from fraction in FRACTIONS
                       select sign + (uint)exponent * EXPONENT_STEP + fraction;
        Array.ForEach(patterns.ToArray(), bits =>
        {
            M.W32(ADDRESS, bits);
            Equal(M.SingleBitsToDouble(bits), BitConverter.DoubleToUInt64Bits(M.RF32(ADDRESS)), bits);
        });
    }

    internal static void SingleStoreBits()
    {
        M.Initialize();
        M.Map(PAGE, LENGTH);
        var patterns = from sign in DOUBLE_SIGNS
                       from exponent in Enumerable.Range(FIRST_EXPONENT, DOUBLE_EXPONENTS)
                       from fraction in DOUBLE_FRACTIONS
                       select sign + (ulong)exponent * DOUBLE_STEP + fraction;
        Array.ForEach(patterns.ToArray(), bits =>
        {
            M.WF32D(ADDRESS, BitConverter.UInt64BitsToDouble(bits));
            Equal(_ExpectedStore(bits), M.R32(ADDRESS), bits);
        });
    }

    internal static void FloatPairs()
    {
        M.Initialize();
        M.Map(PAGE, LENGTH);
        var cpu = new Cpu();
        cpu.gqr[REGISTER] = NONZERO_SCALES;
        uint[] samples = [SIGN_BIT, NAN, MIN_SUBNORMAL, NEGATIVE_NORMAL];
        Array.ForEach(samples, bits =>
        {
            M.W32(ADDRESS, bits);
            M.W32(NEXT, NAN);
            Ps.Load(cpu, ADDRESS, false, REGISTER, out var low, out var high);
            Equal(M.SingleBitsToDouble(bits), BitConverter.DoubleToUInt64Bits(low));
            Equal(M.SingleBitsToDouble(NAN), BitConverter.DoubleToUInt64Bits(high));
            Ps.Store(cpu, ADDRESS, false, REGISTER, high, low);
            Equal(NAN, M.R32(ADDRESS));
            Equal(bits, M.R32(NEXT));
            Ps.Load(cpu, ADDRESS, true, REGISTER, out _, out var padding);
            Equal(UNIT, padding);
            Ps.Store(cpu, ADDRESS, true, REGISTER, low, UNIT);
            Equal(bits, M.R32(ADDRESS));
            Equal(bits, M.R32(NEXT));
        });
    }

    internal static void IndependentFormats()
    {
        M.Initialize();
        M.Map(PAGE, LENGTH);
        var cpu = new Cpu();
        cpu.gqr[REGISTER] = STORE_SHORT;
        Ps.Store(cpu, ADDRESS, false, REGISTER, FIRST, SECOND);
        Equal(PACKED, M.R32(ADDRESS));
        Ps.Load(cpu, ADDRESS, false, REGISTER, out var raw, out _);
        Equal(M.SingleBitsToDouble(PACKED), BitConverter.DoubleToUInt64Bits(raw));
        cpu.gqr[REGISTER] = LOAD_SHORT;
        Ps.Load(cpu, ADDRESS, false, REGISTER, out var first, out var second);
        Equal(FIRST, first);
        Equal(SECOND, second);
        Ps.Store(cpu, ADDRESS, false, REGISTER, first, second);
        Equal(FIRST, M.RF32(ADDRESS));
        Equal(SECOND, M.RF32(NEXT));
    }
}
