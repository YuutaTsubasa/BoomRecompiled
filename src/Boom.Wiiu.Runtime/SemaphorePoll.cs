namespace Boom.Wiiu;

internal sealed class GuestSemaphore(int count)
{
    public int Count = count;
}

internal struct SemaphorePoll
{
    internal enum Step { Idle, Tick, SystemInfo, Sleep, Retry }

    private const int MAX_POLL_PROCESSORS = 2, WARMUP = 4, FIRST = 1, TIMEOUT_MS = 1;
    internal static readonly bool ENABLED = OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid()
        && Environment.ProcessorCount <= MAX_POLL_PROCESSORS;

    private GuestSemaphore? _target;
    private int _misses;
    internal Step Expected { get; private set; }

    internal void BeforeImport(Step step)
    {
        if (step != Expected)
        {
            this = default;
            return;
        }

        Expected = step switch
        {
            Step.Tick => Step.SystemInfo,
            Step.SystemInfo => Step.Sleep,
            Step.Sleep => Step.Retry,
            _ => Step.Idle
        };
    }

    internal void Observe(GuestSemaphore semaphore, int previous)
    {
        if (previous > 0)
        {
            this = default;
            return;
        }

        _misses = _target == semaphore ? Math.Min(WARMUP, _misses + FIRST) : FIRST;
        _target = semaphore;
        Expected = Step.Tick;
    }

    internal bool TryParkUntilRetry(bool quarterMillisecond)
    {
        if (!quarterMillisecond || Expected != Step.Retry || _target is not { } target)
        {
            this = default;
            return false;
        }

        if (_misses < WARMUP) return false;

        lock (target)
        {
            if (target.Count <= 0) Monitor.Wait(target, TIMEOUT_MS);
        }

        return true;
    }
}
