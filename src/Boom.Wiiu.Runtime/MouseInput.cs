using System.Diagnostics;
using static BitHelper;

namespace Boom.Wiiu;

internal sealed class MouseInput
{
    private const int OFF = -1, EMPTY = 0, MAX_CHANGES = 16;
    private const float FULL = 1, DEAD_ZONE = .22f, PIXELS_PER_SECOND = 850;
    private const double MIN_SECONDS = 1.0 / 120, MAX_SECONDS = 1.0 / 15;
    private readonly Lock _gate = new();
    private readonly Queue<uint> _changes = new();
    private readonly uint[] _held = new uint[MouseProfile.BUTTONS + 1];
    private volatile int _owner = OFF;
    private long _last;
    private float _dx, _dy, _speed, _vertical;
    private uint _physical, _sampled;

    internal bool Active => _owner != OFF;

    internal void Capture(int owner, MouseProfile profile, long now)
    {
        lock (_gate)
        {
            _Clear();
            if (owner < EMPTY || !profile.Enabled) return;

            _owner = owner;
            _speed = profile.Sensitivity / (MouseProfile.DEFAULT * PIXELS_PER_SECOND);
            _vertical = profile.InvertY ? FULL : -FULL;
            _last = now;
        }
    }

    private void _Clear()
    {
        _owner = OFF;
        _changes.Clear();
        Array.Clear(_held);
        _physical = _sampled = EMPTY;
        _dx = _dy = EMPTY;
    }

    internal void Release()
    {
        lock (_gate) _Clear();
    }

    internal void Motion(float dx, float dy)
    {
        lock (_gate)
        {
            if (!Active) return;

            _dx += dx;
            _dy += dy * _vertical;
        }
    }

    internal void Button(byte button, uint mask, bool down)
    {
        if (button is < MouseProfile.MIN or > MouseProfile.BUTTONS) return;

        lock (_gate)
        {
            if (!Active) return;

            _held[button] = down ? mask : EMPTY;
            var next = _held.Aggregate(Combine);
            if (next == _physical) return;

            _physical = next;
            if (_changes.Count >= MAX_CHANGES) _changes.Clear();
            _changes.Enqueue(next);
        }
    }

    internal uint Sample(int player, long now, ref float rx, ref float ry)
    {
        if (_owner != player) return EMPTY;

        lock (_gate)
        {
            if (_owner != player) return EMPTY;

            var seconds = Math.Clamp(Stopwatch.GetElapsedTime(_last, now).TotalSeconds, MIN_SECONDS, MAX_SECONDS);
            _last = now;
            _Aim((float)seconds, ref rx, ref ry);
            if (_changes.TryDequeue(out var next)) _sampled = next;
            return _sampled;
        }
    }

    private void _Aim(float seconds, ref float rx, ref float ry)
    {
        var length = MathF.Sqrt(_dx * _dx + _dy * _dy);
        if (length <= EMPTY) return;

        var strength = MathF.Min(FULL, DEAD_ZONE + (FULL - DEAD_ZONE) * length * _speed / seconds);
        rx = _dx / length * strength;
        ry = _dy / length * strength;
        _dx = _dy = EMPTY;
    }
}
