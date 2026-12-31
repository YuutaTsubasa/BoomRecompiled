using System.Diagnostics;

namespace Boom.Wiiu;

internal struct SubcorePolls
{
    private const int BATCH_SIZE = 64, PAUSE_MS = 1, EMPTY = 0;
    private static readonly TimeSpan BURST = TimeSpan.FromMilliseconds(PAUSE_MS);
    private int _count;
    private long? _previous;

    internal void Observe(bool blocking, Func<long> clock, Action<int> pause)
    {
        if (!blocking)
        {
            this = default;
            return;
        }

        if (++_count < BATCH_SIZE) return;

        _count = EMPTY;
        var now = clock();
        var previous = _previous;
        _previous = now;
        if (previous is not { } start || Stopwatch.GetElapsedTime(start, now) >= BURST) return;

        pause(PAUSE_MS);
        _previous = clock();
    }
}
