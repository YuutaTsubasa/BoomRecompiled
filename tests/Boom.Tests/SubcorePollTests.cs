using System.Diagnostics;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SubcorePollTests
{
    private const int POLL_BATCH = 64, FIRST_POLL = 1, NO_PAUSES = 0, ONE_MS = 1, TWO_PAUSES = 2;

    internal static void SustainedPolling()
    {
        var first = new Wiiu.SubcorePolls();
        var second = new Wiiu.SubcorePolls();
        var pauses = new List<int>();
        var millisecond = Stopwatch.Frequency / TimeSpan.MillisecondsPerSecond;
        var now = Stopwatch.Frequency;
        long Clock() => now;
        void Pause(int ms)
        {
            pauses.Add(ms);
            now += millisecond * ms;
        }

        var batch = Enumerable.Range(FIRST_POLL, POLL_BATCH).ToList();
        void Batch(bool blocking) => batch.ForEach(_ => first.Observe(blocking, Clock, Pause));

        Batch(false);
        Batch(false);
        Batch(true);
        now += millisecond;
        Batch(true);
        batch.ForEach(_ => second.Observe(true, Clock, Pause));
        Equal(NO_PAUSES, pauses.Count);
        Batch(true);
        Batch(true);
        Equal(TWO_PAUSES, pauses.Count);
        Equal(ONE_MS, pauses.Distinct().Single());
        Batch(false);
        Batch(true);
        Equal(TWO_PAUSES, pauses.Count);
    }
}
