using System.Diagnostics;
using System.Collections.Concurrent;

namespace Boom;

// The GPU thread counts completed swaps. The window thread samples them
// independently, so a stalled renderer still reports zero.
internal sealed class FrameRate
{
    internal static readonly FrameRate Game = new();
    private int _frames;
    private long? _start;

    internal bool Presented(bool success)
    {
        if (success) Interlocked.Increment(ref _frames);
        return success;
    }

    internal int? Sample(long now)
    {
        var elapsed = now - _start;
        if (elapsed < Stopwatch.Frequency) return null;

        _start = now;
        var frames = Interlocked.Exchange(ref _frames, 0);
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
            if (queue.TryTake(out var next, POLL_MS)) dispatch(next);
            if (queue.IsCompleted) return true;

            tick();
            return false;
        });
    }

    private const double ROUND = .5;
    private const float COMPLETE = 1;
    private readonly double _period = fps > 0 ? (double)Stopwatch.Frequency / fps : START_PHASE;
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
