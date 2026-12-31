using static BitHelper;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Boom.Wiiu;

internal sealed class FunctionIndex
{
    private readonly record struct Page(int FirstFunction, uint Starts);

    private const int WORD_SHIFT = 2, PAGE_SHIFT = 7, SLOT_MASK = 31, NOT_FOUND = -1, FIRST_INDEX = 0;
    private const uint ALIGNMENT_MASK = 3;

    private readonly uint[] _addresses;
    private readonly uint _firstPage;
    private readonly Page[] _pages = [];

    public FunctionIndex(uint[] addresses)
    {
        _addresses = addresses;
        if (addresses.Length == 0) return;

        _firstPage = ShiftRight(addresses[FIRST_INDEX], PAGE_SHIFT);
        var count = ShiftRight(addresses[^1], PAGE_SHIFT) - _firstPage + 1;
        if (count > addresses.Length) return;

        if (addresses.Where((address, index) =>
                HasAny(address, ALIGNMENT_MASK) || index > FIRST_INDEX && addresses[index - 1] >= address).Any()) return;

        _pages = new Page[count];
        var next = FIRST_INDEX;
        Array.ForEach(addresses, address =>
        {
            ref var page = ref _pages[ShiftRight(address, PAGE_SHIFT) - _firstPage];
            var first = page.Starts == 0 ? next : page.FirstFunction;
            page = new Page(first, Combine(page.Starts, _StartBit(address)));
            next++;
        });
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Find(uint address)
    {
        if (_pages.Length == 0) return Array.BinarySearch(_addresses, address);

        var offset = ShiftRight(address, PAGE_SHIFT) - _firstPage;
        if (offset >= _pages.Length || HasAny(address, ALIGNMENT_MASK)) return NOT_FOUND;

        var page = _pages[offset];
        var bit = _StartBit(address);
        if (!HasAny(page.Starts, bit)) return NOT_FOUND;

        return page.FirstFunction + BitOperations.PopCount(Mask(page.Starts, bit - 1));
    }

    private static uint _StartBit(uint address) => Flag(Mask((int)ShiftRight(address, WORD_SHIFT), SLOT_MASK));
}
