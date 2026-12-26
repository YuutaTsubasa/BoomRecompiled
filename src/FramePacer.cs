using System.Diagnostics;

namespace Boom;

// Sample the last pair one source interval behind real time. A late worker
// skips missed deadlines instead of presenting several frames back to back.
internal sealed class FramePacer(int fps)
{
    private const int GAP_LIMIT = 8;
    private const double ROUND = .5;
    private const float COMPLETE = 1;
    private readonly double _period = fps > 0 ? (double)Stopwatch.Frequency / fps : 0;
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
            _interval = 0;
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
            // Snap near-integral ratios to suppress tiny timing errors at 30/60 Hz.
            var steps = Math.Round(_interval / _period);
            var duration = Math.Abs(_interval - steps * _period) < _period / 8 ? steps * _period : _interval;
            fraction = (float)Math.Clamp((Math.Max(0, deadline - _last) + _period) / duration, 0, COMPLETE);
        }

        _pending = fraction < COMPLETE;
        return true;
    }
}
