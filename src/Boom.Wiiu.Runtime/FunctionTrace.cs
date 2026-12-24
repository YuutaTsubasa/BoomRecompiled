using System.Collections.Concurrent;

namespace Boom.Wiiu;

public static class FunctionTrace
{
    private const string REPORT_HEADER = "# {0:F0} s; share of samples per thread (last function entered)";
    private const string GROUP_HEADER = "== {0} ({1} samples)";
    private const string SAMPLE_ROW = "  {0,5:F1}%  {1:X8}";
    private const string PROFILE_FILE = "profile_{0:F0}.txt";
    private const string CALL_ROW = "{0:X8} {1} {2}";
    private const string TRACE_LOG = "[trace] wrote {0} ({1} functions)";

    private const int FIRST_CALL = 1, INITIAL_ORDER = 0;

    public static volatile bool On;
    private static ConcurrentDictionary<(uint Addr, string Thread), (long Order, int Count)> _calls = new();
    private static long _order;

    private static Timer? _sampler;
    private const int SAMPLE_INTERVAL_MS = 1, REPORT_SECONDS = 30;

    public static void StartSampler()
    {
        var counts = new Dictionary<(string Thread, uint Fn), int>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var next = REPORT_SECONDS;
        _sampler = new Timer(_ =>
        {
            if (Threads.HasExited) return;

            Threads.Live.ToList().ForEach(thread =>
            {
                if (thread.Cpu is not { } cpu) return;

                var key = (thread.Name, cpu.Fn);
                counts[key] = counts.GetValueOrDefault(key) + 1;
            });
            if (clock.Elapsed.TotalSeconds >= next)
            {
                next += REPORT_SECONDS;
                _WriteProfile(counts, clock.Elapsed.TotalSeconds);
                counts.Clear();
            }

            _sampler?.Change(SAMPLE_INTERVAL_MS, Timeout.Infinite);
        }, null, Timeout.Infinite, Timeout.Infinite);
        _sampler.Change(SAMPLE_INTERVAL_MS, Timeout.Infinite);
    }

    private static void _WriteProfile(Dictionary<(string Thread, uint Fn), int> counts, double seconds)
    {
        const int maxFunctions = 40;
        const double percent = 100.0;
        var lines = new List<string> { string.Format(REPORT_HEADER, seconds) };
        counts.GroupBy(k => k.Key.Thread).OrderByDescending(g => g.Sum(k => k.Value)).ToList().ForEach(group =>
        {
            var total = group.Sum(k => k.Value);
            lines.Add(string.Format(GROUP_HEADER, group.Key, total));
            lines.AddRange(group.OrderByDescending(k => k.Value).Take(maxFunctions)
                .Select(k => string.Format(SAMPLE_ROW, percent * k.Value / total, k.Key.Fn)));
        });
        File.WriteAllLines(string.Format(PROFILE_FILE, seconds), lines);
    }

    public static void Enter(uint address)
    {
        const string missingName = "?";
        var thread = Threads.TryCurrent?.Name ?? missingName;
        _calls.AddOrUpdate((address, thread), _ => (Interlocked.Increment(ref _order), FIRST_CALL), (_, v) => (v.Order, v.Count + 1));
    }

    internal static void Begin()
    {
        _calls = new();
        _order = INITIAL_ORDER;
        On = true;
    }

    internal static void End(string path)
    {
        On = false;
        File.WriteAllLines(path, _calls.OrderBy(k => k.Value.Order).Select(k => string.Format(CALL_ROW, k.Key.Addr, k.Value.Count, k.Key.Thread)));
        Log.Write(string.Format(TRACE_LOG, path, _calls.Count));
    }
}
