using Boom.Wiiu;
using static Boom.Tests.Check;
using Step = Boom.Wiiu.SemaphorePoll.Step;

namespace Boom.Tests;

internal static class SemaphorePollTests
{
    private const int EMPTY = 0, SIGNALED = 1, BEFORE_THRESHOLD = 3;

    internal static void RepeatedMisses()
    {
        var target = new GuestSemaphore(EMPTY);
        var poll = _WarmUp(target);
        var other = new SemaphorePoll();
        Equal(false, _Cycle(ref other, target));
        Equal(true, _Cycle(ref poll, target));
        Equal(EMPTY, target.Count);
        Equal(true, _Cycle(ref poll, target));
        Equal(false, _Cycle(ref poll, new GuestSemaphore(EMPTY)));
    }

    internal static void InterruptedSequence()
    {
        var target = new GuestSemaphore(EMPTY);
        var poll = _WarmUp(target);
        Equal(false, _Cycle(ref poll, target, false));
        Equal(false, _Cycle(ref poll, target));

        poll = _WarmUp(target);
        poll.BeforeImport(Step.Idle);
        Equal(false, _Cycle(ref poll, target));

        poll = _WarmUp(target);
        poll.BeforeImport(Step.Retry);
        poll.Observe(target, EMPTY);
        poll.BeforeImport(Step.SystemInfo);
        poll.BeforeImport(Step.Sleep);
        Equal(false, poll.TryParkUntilRetry(true));
        Equal(Step.Idle, poll.Expected);
    }

    internal static void SignalBeforeSleep()
    {
        var target = new GuestSemaphore(EMPTY);
        var poll = _WarmUp(target);
        _Miss(ref poll, target);
        target.Count = SIGNALED;
        Equal(true, poll.TryParkUntilRetry(true));
        Equal(SIGNALED, target.Count);
        poll.BeforeImport(Step.Retry);
        poll.Observe(target, target.Count--);
        Equal(Step.Idle, poll.Expected);
        Equal(false, _Cycle(ref poll, target));
    }

    private static SemaphorePoll _WarmUp(GuestSemaphore target)
    {
        var poll = new SemaphorePoll();
        Enumerable.Range(EMPTY, BEFORE_THRESHOLD).ToList().ForEach(_ => Equal(false, _Cycle(ref poll, target)));
        return poll;
    }

    private static bool _Cycle(ref SemaphorePoll poll, GuestSemaphore target, bool quarterMillisecond = true)
    {
        _Miss(ref poll, target);
        return poll.TryParkUntilRetry(quarterMillisecond);
    }

    private static void _Miss(ref SemaphorePoll poll, GuestSemaphore target)
    {
        poll.BeforeImport(Step.Retry);
        poll.Observe(target, EMPTY);
        poll.BeforeImport(Step.Tick);
        poll.BeforeImport(Step.SystemInfo);
        poll.BeforeImport(Step.Sleep);
    }
}
