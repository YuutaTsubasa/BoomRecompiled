namespace Boom.Ctr;

internal struct SlingshotDrag
{
    internal const float DISABLED = -1f;
    private const float RELEASE = .15f, START = .35f, FULL = 1f;
    private const ushort CENTER = 160, GRAB = 48, BOTTOM = 218;
    private const int IDLE = 0, GRAB_SAMPLES = 4, PULL_SAMPLES = 10, HOLD_SAMPLES = 4;
    private bool _armed;
    private int _samples;
    private float _peak;

    internal bool Sample(float axis, bool active, out ushort x, out ushort y)
    {
        x = CENTER;
        y = GRAB;
        if (!active || axis < 0)
        {
            this = default;
            return false;
        }

        if (axis <= RELEASE)
        {
            _armed = true;
            if (_samples == 0 || _samples >= GRAB_SAMPLES + PULL_SAMPLES + HOLD_SAMPLES)
            {
                _samples = IDLE;
                _peak = IDLE;
                return false;
            }
        }

        if (!_armed || (_samples == 0 && axis < START)) return false;

        _peak = Math.Min(FULL, Math.Max(_peak, axis));
        int step = Math.Clamp(++_samples - GRAB_SAMPLES, IDLE, PULL_SAMPLES);
        y = (ushort)(GRAB + (BOTTOM - GRAB) * Math.Min(_peak, (float)step / PULL_SAMPLES));
        return true;
    }
}
