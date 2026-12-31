using System.Diagnostics;
using System.Collections.Concurrent;

namespace Boom;

internal sealed class FrameRate
{
    internal static FrameRate Game { get; } = new();
    private int _presentedFrames;
    private long? _start;

    internal bool Presented(bool success)
    {
        if (success) Interlocked.Increment(ref _presentedFrames);
        return success;
    }

    internal int? SampleTitle(long now, FrameRate? lcd, int target)
    {
        var output = Sample(now);
        var updates = lcd?.Sample(now);
        return target == VideoOptions.NATIVE && lcd != null ? updates : output;
    }

    internal int? Sample(long now)
    {
        var elapsed = now - _start;
        if (elapsed < Stopwatch.Frequency) return null;

        _start = now;
        const int resetCount = 0;
        var frames = Interlocked.Exchange(ref _presentedFrames, resetCount);
        return elapsed is long ticks ? (int)Math.Round((double)frames * Stopwatch.Frequency / ticks) : null;
    }
}

internal sealed class FramePacer(int fps)
{
    private const long FIRST_FRAME = 0;
    private const int GAP_LIMIT = 8, POLL_MS = 1;
    private const double TOLERANCE = .125, START_PHASE = 0;
    internal static void Consume<T>(BlockingCollection<T> queue, Func<T, bool> dispatch, Action? tick)
    {
        if (tick == null)
        {
            queue.GetConsumingEnumerable().All(dispatch);
            return;
        }

        const long start = 0, step = 1;
        Enumerable.InfiniteSequence(start, step).First(_ =>
        {
            var timeout = VideoOptions.TargetFps == VideoOptions.NATIVE ? Timeout.Infinite : POLL_MS;
            if (queue.TryTake(out var next, timeout) && !dispatch(next)) return true;

            if (queue.IsCompleted) return true;

            tick();
            return false;
        });
    }

    private const double ROUND = .5;
    private const float COMPLETE = 1;
    internal int Rate { get; private set; } = fps;
    private double _period = _Period(fps);
    private static double _Period(int rate) => rate > 0 ? (double)Stopwatch.Frequency / rate : START_PHASE;

    internal void SetRate(int rate)
    {
        if (Rate == rate) return;

        Rate = rate;
        _period = _Period(rate);
        Reset();
    }

    private long _last;
    private double _next, _phaseStart, _duration;
    private bool _first = true, _pending;

    internal void Reset()
    {
        _first = true;
        _pending = false;
    }

    internal void Push(long now)
    {
        var interval = now - _last;
        if (_first || interval <= 0 || interval > Stopwatch.Frequency / GAP_LIMIT)
        {
            interval = FIRST_FRAME;
            _next = now;
        }

        (_phaseStart, _duration) = _Timing(now, interval);
        _last = now;
        _first = false;
        _pending = true;
    }

    private (double Start, double Duration) _Timing(long now, long interval)
    {
        if (_period <= 0 || interval <= _period) return (now, interval);

        var duration = Math.Round(interval / _period) * _period;
        var tolerance = _period * TOLERANCE;
        if (Math.Abs(interval - duration) >= tolerance) return (now, interval);

        var lead = _next - now;
        var start = lead > START_PHASE && lead < _period - tolerance ? _next : now;
        return (start, duration);
    }

    internal bool Due(long now, out float fraction)
    {
        fraction = COMPLETE;
        if (!_pending || _period <= 0 || now + ROUND < _next) return false;

        var skipped = Math.Floor((now + ROUND - _next) / _period);
        var deadline = _next + skipped * _period;
        _next = deadline + _period;
        if (_duration > _period)
        {
            if (_next - _phaseStart < _period * TOLERANCE) _next += _period;

            var elapsed = Math.Max(START_PHASE, deadline - _phaseStart);
            var rounded = Math.Round(elapsed / _period) * _period;
            if (Math.Abs(rounded - elapsed) < _period * TOLERANCE) elapsed = rounded;
            fraction = (float)Math.Clamp((elapsed + _period) / _duration, START_PHASE, COMPLETE);
        }

        _pending = fraction < COMPLETE;
        return true;
    }
}
