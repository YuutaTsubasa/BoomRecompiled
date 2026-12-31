using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class BlockingWorkerPollTests
{
    private const uint WORKER = 0x1000, CALLER = 0x10DC, OTHER = 0x2000, DISABLED = 0;
    private const int FIRST = 1, BELOW_THRESHOLD = 255, NONE = 0, ONE_MS = 1;
    private static readonly RplSymbol WORK = new(
        "DoWork__Q3_10JobManager15BlockingBackEnd28CBlockingBackEndWorkerThreadFv", WORKER, 0x4A8, 0, 0);

    internal static void WorkerScope()
    {
        Equal(DISABLED, BlockingWorkerPoll.FindWaitReturn([]));
        Equal(DISABLED, BlockingWorkerPoll.FindWaitReturn([WORK with { Name = string.Empty }]));
        Equal(DISABLED, BlockingWorkerPoll.FindWaitReturn([WORK with { Size = DISABLED }]));
        Equal(DISABLED, BlockingWorkerPoll.FindWaitReturn([WORK with { Value = uint.MaxValue }]));
        Equal(CALLER, BlockingWorkerPoll.FindWaitReturn([WORK]));
        Equal(null, BlockingWorkerPoll.AfterWait(DISABLED, DISABLED));
        Equal(null, BlockingWorkerPoll.AfterWait(OTHER, CALLER));
    }

    internal static void EmptyQueue()
    {
        var first = BlockingWorkerPoll.AfterWait(CALLER, CALLER)!;
        var second = BlockingWorkerPoll.AfterWait(CALLER, CALLER)!;
        var delays = new List<int>();
        var burst = Enumerable.Range(FIRST, BELOW_THRESHOLD).ToList();
        burst.ForEach(_ => first.Compare(CALLER, true, delays.Add));
        second.Compare(CALLER, true, delays.Add);
        first.Compare(CALLER, false, delays.Add);
        burst.ForEach(_ => first.Compare(CALLER, true, delays.Add));
        Equal(NONE, delays.Count);
        Equal(first, first.Compare(CALLER, true, delays.Add));
        burst.ForEach(_ => first.Compare(CALLER, true, delays.Add));
        Equal(null, first.Compare(OTHER, true, delays.Add));
        Equal(ONE_MS, delays.Single());
    }
}
