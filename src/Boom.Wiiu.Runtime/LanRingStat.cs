using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal readonly record struct LanRingStat(uint Manager, uint Entry, uint Count)
{
    private const int WORD = sizeof(uint);
    private const string PROGRESS = "Get_GameProgress__9BRBUIVarsFv";
    private const string CHANGED = "The local ring statistic changed during the LAN exchange.";
    private const uint FUNCTION = 0x0329AF94, LENGTH = 0x4A8, ROOT = 0x10668D98;
    private const uint KEY = 0x10F00001, TYPE = 0x200000;
    private const uint BEGIN = 4, END = 8, STRIDE = 24, VALUE = 12, CACHE = 32;
    private const uint MAX_BYTES = 60000, FIRST = 0;

    internal static bool Supported(IEnumerable<RplSymbol> symbols) =>
        symbols.Any(s => s.Name == PROGRESS && s.Value == FUNCTION && s.Size == LENGTH);

    private static bool _Valid(uint pointer, uint size) =>
        pointer >= Runtime.DEFAULT_HEAP_START && pointer < Runtime.DEFAULT_HEAP_END &&
        size <= Runtime.DEFAULT_HEAP_END - pointer && pointer % WORD == 0 && M.IsMapped(pointer, size);

    private static bool _Matches(uint entry) => M.R32(entry) == KEY && M.R32(entry + WORD) == TYPE;

    internal static LanRingStat? Read()
    {
        if (!M.IsMapped(ROOT, WORD)) return null;

        var manager = M.R32(ROOT);
        if (!_Valid(manager, CACHE + STRIDE)) return null;

        var start = M.R32(manager + BEGIN);
        var end = M.R32(manager + END);
        if (end <= start || end - start > MAX_BYTES || (end - start) % STRIDE != 0 || !_Valid(start, end - start))
            return null;

        var entry = Enumerable.Range((int)FIRST, (int)((end - start) / STRIDE))
            .Select(index => start + (uint)index * STRIDE).SingleOrDefault(_Matches);
        if (entry == FIRST) return null;

        return new(manager, entry, M.R32(entry + VALUE));
    }

    internal void Apply(uint expected, uint target)
    {
        if (target > LanRings.LIMIT || expected != Count || Read() != this) throw new InvalidDataException(CHANGED);

        M.W32(Entry + VALUE, target);
        var cache = Manager + CACHE;
        if (_Matches(cache)) M.W32(cache + VALUE, target);
        if (Read()?.Count != target) throw new InvalidDataException(CHANGED);
    }
}
