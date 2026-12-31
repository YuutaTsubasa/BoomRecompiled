using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class FunctionIndexTests
{
    private const uint FIRST_ADDRESS = 0, BASE = 0x02000000, IMPORT = 0xC5000000, LAST_WORD = 0xFFFFFFFC;
    private const int PAGE = 128, WORD = sizeof(uint), RANGE = PAGE * 4, AFTER_GAP = RANGE - PAGE, NOT_FOUND = -1;

    internal static void DispatchLookup()
    {
        _Check([BASE, BASE + WORD, BASE + PAGE - WORD, BASE + PAGE, BASE + AFTER_GAP], BASE - WORD);
        _Check(Enumerable.Range(0, PAGE / WORD).Select(i => (uint)(i * WORD)).ToArray(), FIRST_ADDRESS);
        _Check([LAST_WORD - PAGE, LAST_WORD - WORD, LAST_WORD], LAST_WORD - PAGE);
    }

    internal static void SparseLookup()
    {
        _Check([], BASE);
        _Check([BASE, IMPORT], BASE);
        _Check([BASE, BASE + 1], BASE);
        _Check([BASE, BASE, BASE + WORD], BASE);
    }

    private static void _Check(uint[] addresses, uint start)
    {
        var index = new FunctionIndex(addresses);
        var probes = Enumerable.Range(0, RANGE).Select(offset => unchecked(start + (uint)offset));
        Array.ForEach(probes.Concat(addresses).Append(IMPORT).Append(uint.MaxValue).ToArray(), address =>
        {
            var expected = Array.BinarySearch(addresses, address);
            var actual = index.Find(address);
            Equal(expected < 0 ? NOT_FOUND : expected, actual < 0 ? NOT_FOUND : actual, address);
        });
    }
}
