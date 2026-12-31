using Boom.Formats.Wiiu;
using System.Diagnostics;

namespace Boom.Wiiu;

internal sealed class NativeFrameLimit
{
    private const string LIMIT = "LimitFramerate__29__N_13_DriverD3D_cpp_d5d1638eFv";
    private const string GET_INT = "GetIVal__23CXConsoleVariableIntRefCFv";
    private const uint LIMIT_SIZE = 408, GETTER_SIZE = 12, RETURN_OFFSET = 0x80;
    private const uint ORIGINAL = 30, TARGET = 60;
    private const long INACTIVE = 0;
    private const int SLEEP_MS = 1, SPIN_COUNT = 32, FIRST = 0, STEP = 1;
    private const int SPIN_MS = 2, MS_PER_SECOND = 1000;
    private static readonly long SPIN_THRESHOLD = Stopwatch.Frequency * SPIN_MS / MS_PER_SECOND;
    private static readonly long PERIOD = (long)Math.Round((double)Stopwatch.Frequency / TARGET);

    private readonly uint _caller;
    private readonly Func<long> _timestamp;
    private readonly Action<long> _waitUntil;
    private readonly uint _getter;
    private long _deadline;

    private NativeFrameLimit(uint caller, uint getter, Func<long> timestamp, Action<long> waitUntil)
    {
        _caller = caller;
        _getter = getter;
        _timestamp = timestamp;
        _waitUntil = waitUntil;
    }

    internal static NativeFrameLimit? Create(IReadOnlyList<RplSymbol> symbols,
        Func<long>? timestamp = null, Action<long>? waitUntil = null)
    {
        var limit = symbols.FirstOrDefault(s => s.Name == LIMIT && s.Size == LIMIT_SIZE).Value;
        var getter = symbols.FirstOrDefault(s => s.Name == GET_INT && s.Size == GETTER_SIZE).Value;
        if (limit == 0 || getter == 0 || limit > uint.MaxValue - RETURN_OFFSET) return null;

        return new(limit + RETURN_OFFSET, getter, timestamp ?? Stopwatch.GetTimestamp, waitUntil ?? _WaitUntil);
    }

    internal bool Matches(uint caller, uint target) => caller == _caller && target == _getter;

    internal uint Apply(uint rate, bool enabled)
    {
        if (!enabled || rate != ORIGINAL)
        {
            _deadline = INACTIVE;
            return rate;
        }

        if (_deadline == INACTIVE)
        {
            _deadline = _timestamp() + PERIOD;
            return rate;
        }

        if (_deadline > _timestamp()) _waitUntil(_deadline);
        _deadline = _timestamp() + PERIOD;
        return TARGET;
    }

    private static void _WaitUntil(long deadline)
    {
        Enumerable.InfiniteSequence(FIRST, STEP).First(_ =>
        {
            var remaining = deadline - Stopwatch.GetTimestamp();
            if (remaining <= 0) return true;

            if (remaining > SPIN_THRESHOLD) Thread.Sleep(SLEEP_MS);
            else Thread.SpinWait(SPIN_COUNT);
            return false;
        });
    }
}
