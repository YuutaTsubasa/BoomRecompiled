using System.Diagnostics;
using static BitHelper;

namespace Boom.Wiiu;

internal sealed class MouseInput
{
    private const int OFF = -1, EMPTY = 0, MAX_CHANGES = 16;
    private const float FULL = 1, DEAD_ZONE = .22f, PIXELS_PER_SECOND = 850;
    private const float MAX_GAIN = 6, SWIPE_SECONDS = 1f / 30;
    private const double MIN_SECONDS = 1.0 / 120, MAX_SECONDS = 1.0 / 15;
    private readonly Lock _gate = new();
    private readonly Queue<uint> _changes = new();
    private readonly uint[] _held = new uint[MouseProfile.BUTTONS + 1];
    private volatile int _owner = OFF;
    private long _last;
    private float _dx, _dy, _speed, _vertical;
    private float _directionX, _directionY, _remaining;
    private uint _physical, _sampled;

    internal bool Active => _owner != OFF;

    internal void Capture(int owner, MouseProfile profile, long now)
    {
        lock (_gate)
        {
            _Clear();
            if (owner < EMPTY || !profile.Enabled) return;

            _owner = owner;
            _speed = _Gain(profile.Sensitivity) / PIXELS_PER_SECOND;
            _vertical = profile.InvertY ? FULL : -FULL;
            _last = now;
        }
    }

    private static float _Gain(int sensitivity)
    {
        var linear = (float)sensitivity / MouseProfile.DEFAULT;
        var high = Math.Max(EMPTY, sensitivity - MouseProfile.DEFAULT) / (float)(MouseProfile.MAX - MouseProfile.DEFAULT);
        return linear + high * high * (MAX_GAIN - (float)MouseProfile.MAX / MouseProfile.DEFAULT);
    }

    private void _Clear()
    {
        _owner = OFF;
        _changes.Clear();
        Array.Clear(_held);
        _physical = _sampled = EMPTY;
        _dx = _dy = _remaining = EMPTY;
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

            if (dx == EMPTY && dy == EMPTY) return;

            _remaining = EMPTY;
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
        if (length > EMPTY)
        {
            _directionX = _dx / length;
            _directionY = _dy / length;
            _remaining = length * _speed;
            _dx = _dy = EMPTY;
        }
        else if (seconds >= MAX_SECONDS || rx != EMPTY || ry != EMPTY) _remaining = EMPTY;

        if (_remaining <= EMPTY) return;

        var strength = DEAD_ZONE + (FULL - DEAD_ZONE) * MathF.Min(FULL, _remaining / seconds);
        rx = _directionX * strength;
        ry = _directionY * strength;
        const float minimumCarry = .001f;
        _remaining = _remaining - seconds < minimumCarry ? EMPTY : Math.Min(_remaining - seconds, SWIPE_SECONDS);
    }
}
