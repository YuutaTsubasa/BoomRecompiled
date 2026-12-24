using Boom.Ctr;
using PowerCpu = Boom.Wiiu.Cpu;
using Power = Boom.Wiiu.Ppc;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CpuTests
{
    private const uint SIGN = 0x80000000;
    private static readonly uint[] BOUNDARIES = [0, 1, int.MaxValue, SIGN, uint.MaxValue - 1, uint.MaxValue];

    internal static void ArithmeticFlags()
    {
        const uint carryClear = 0, carrySet = 1;
        var arm = new Cpu();
        var power = new PowerCpu();
        var cases = from a in BOUNDARIES
                    from b in BOUNDARIES
                    from carry in new uint[] { carryClear, carrySet }
                    select (a, b, carry);
        cases.ToList().ForEach(test =>
        {
            var (a, b, carry) = test;
            var sum = (ulong)a + b + carry;
            var signedSum = (long)(int)a + (int)b + carry;
            var overflow = signedSum is > int.MaxValue or < int.MinValue;
            arm.C = carry != 0;
            Equal((uint)sum, Alu.Adc(arm, a, b), test);
            Equal(((int)sum < 0, (uint)sum == 0, sum > uint.MaxValue, overflow), (arm.N, arm.Z, arm.C, arm.V), test);
            Equal((uint)sum, Power.Adc(power, a, b, carry), test);
            Equal(sum > uint.MaxValue, power.ca, test);

            var borrow = carrySet - carry;
            var difference = (long)a - b - borrow;
            var signedDifference = (long)(int)a - (int)b - borrow;
            var subtractOverflow = signedDifference is > int.MaxValue or < int.MinValue;
            arm.C = carry != 0;
            Equal((uint)difference, Alu.Sbc(arm, a, b), test);
            Equal(((int)difference < 0, (uint)difference == 0, difference >= 0, subtractOverflow), (arm.N, arm.Z, arm.C, arm.V), test);
        });
    }

    internal static void ShiftBoundaries()
    {
        const int left = 0, logicalRight = 1, arithmeticRight = 2, rotateRight = 3, width = 32;
        const uint operand = SIGN + 1, cleared = 0;
        const int unchanged = 0, discardLowBit = 1;
        Equal(operand, Alu.Shift(left, operand, unchanged, true, out var carry));
        Equal(true, carry);
        Equal(cleared, Alu.Shift(logicalRight, operand, width, false, out carry));
        Equal(true, carry);
        Equal(cleared, Alu.Shift(left, operand, width + 1, true, out carry));
        Equal(false, carry);
        Equal(uint.MaxValue, Alu.Shift(arithmeticRight, operand, width, false, out carry));
        Equal(true, carry);
        Equal(operand, Alu.Shift(rotateRight, operand, width, false, out carry));
        Equal(true, carry);

        var power = new PowerCpu();
        const uint negativeEven = uint.MaxValue - 1;
        Equal(uint.MaxValue, Power.Sraw(power, negativeEven, discardLowBit));
        Equal(false, power.ca);
        Equal(uint.MaxValue, Power.Sraw(power, uint.MaxValue, discardLowBit));
        Equal(true, power.ca);
    }

    internal static void RegisterAliasing()
    {
        const int lastDouble = 15, lowSingle = 30, highSingle = 31;
        const ulong pair = 0x400000003F800000, updated = 0xBF8000003F800000;
        const float low = 1, high = 2, replacement = -1;
        var arm = new Cpu();
        arm.SetD(lastDouble, pair);
        Equal(low, arm.Fs(lowSingle));
        Equal(high, arm.Fs(highSingle));
        arm.SetFs(highSingle, replacement);
        Equal(updated, arm.D(lastDouble));
    }

    internal static void ConditionRegister()
    {
        const int first = 0, middle = 3, last = 7;
        const uint unordered = 1, preserved = 0x80010004, transferred = 0x800100E4;
        const uint flags = 0xE0000000, cleared = 0;
        const int negative = -1, reference = 0;
        var power = new PowerCpu();
        Power.CmpS(power, first, negative, reference);
        Power.CmpU(power, last, uint.MaxValue, reference);
        Power.FCmp(power, middle, double.NaN, reference);
        Equal(unordered, Power.GetCrField(power, middle));
        Equal(preserved, power.cr);
        Power.WriteXer(power, flags);
        Power.Mcrxr(power, last - 1);
        Equal(transferred, power.cr);
        Equal(cleared, Power.ReadXer(power));
    }
}
