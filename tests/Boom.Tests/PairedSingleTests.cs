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
