using Boom.Ctr.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PicaSignatureTests
{
    private const int REGISTERS = 0x300, LIGHT_COUNT = 0x1C2, LIGHT_DISABLE = 0x1C6, ORDER = 0x1D9;
    private const uint LAST_LIGHT = 7, REVERSED = 0x01234567, OFF = 1, FIRST = 0;

    internal static void Programs()
    {
        var registers = new uint[REGISTERS];
        registers[LIGHT_DISABLE] = OFF;
        _Compare(registers);
        registers[LIGHT_DISABLE] = FIRST;
        _Compare(registers);
        registers[LIGHT_COUNT] = LAST_LIGHT;
        registers[ORDER] = REVERSED;
        _Compare(registers);
    }

    private static void _Compare(uint[] registers)
    {
        var text = PicaFragment.Key(registers);
        var expected = PicaFragment.Capture(registers);
        var programs = new Dictionary<PicaFragment.Signature, string> { [expected] = text };
        Array.ForEach(Enumerable.Range((int)FIRST, registers.Length).ToArray(), index =>
        {
            var original = registers[index];
            registers[index] = BitHelper.Invert(original);
            Equal(PicaFragment.Key(registers) == text, programs.ContainsKey(PicaFragment.Capture(registers)));
            registers[index] = original;
        });
        Equal(expected, PicaFragment.Capture(registers));
    }
}
