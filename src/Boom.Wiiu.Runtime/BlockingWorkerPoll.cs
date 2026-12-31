using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class BlockingWorkerPoll
{
    private const string WORK = "DoWork__Q3_10JobManager15BlockingBackEnd28CBlockingBackEndWorkerThreadFv";
    internal const uint DISABLED = 0;
    private const uint WORK_SIZE = 0x4A8, WAIT_RETURN = 0xDC;
    private const int COMPARISONS = 256, START = 0, PAUSE_MS = 1;
    private readonly uint _caller;
    private int _equal;

    private BlockingWorkerPoll(uint caller) => _caller = caller;

    internal static uint FindWaitReturn(IEnumerable<RplSymbol> symbols)
    {
        var address = symbols.FirstOrDefault(s => s.Name == WORK && s.Size == WORK_SIZE).Value;
        return address is DISABLED or > uint.MaxValue - WAIT_RETURN ? DISABLED : address + WAIT_RETURN;
    }

    internal static BlockingWorkerPoll? AfterWait(uint caller, uint expected) =>
        expected != DISABLED && caller == expected ? new(caller) : null;

    internal BlockingWorkerPoll? Compare(uint caller, bool equal, Action<int> pause)
    {
        if (_caller != caller) return null;

        if (!equal) _equal = START;
        else if (++_equal >= COMPARISONS)
        {
            _equal = START;
            pause(PAUSE_MS);
        }

        return this;
    }
}
