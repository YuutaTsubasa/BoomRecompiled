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

    private long _last, _interval;
    private double _next;
    private bool _first = true, _pending;

    internal void Reset()
    {
        _first = true;
        _pending = false;
    }

    internal void Push(long now)
    {
        _interval = now - _last;
        if (_first || _interval <= 0 || _interval > Stopwatch.Frequency / GAP_LIMIT)
        {
            _interval = FIRST_FRAME;
            _next = now;
        }

        _last = now;
        _first = false;
        _pending = true;
    }

    internal bool Due(long now, out float fraction)
    {
        fraction = COMPLETE;
        if (!_pending || _period <= 0 || now + ROUND < _next) return false;

        var skipped = Math.Floor((now + ROUND - _next) / _period);
        var deadline = _next + skipped * _period;
        _next = deadline + _period;
        if (_interval > _period)
        {
            var steps = Math.Round(_interval / _period);
            var duration = Math.Abs(_interval - steps * _period) < _period * TOLERANCE ? steps * _period : _interval;
            var elapsed = Math.Max(START_PHASE, deadline - _last);
            var rounded = Math.Round(elapsed / _period) * _period;
            if (Math.Abs(rounded - elapsed) < _period * TOLERANCE) elapsed = rounded;
            fraction = (float)Math.Clamp((elapsed + _period) / duration, START_PHASE, COMPLETE);
        }

        _pending = fraction < COMPLETE;
        return true;
    }
}
