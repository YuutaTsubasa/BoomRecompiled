namespace Boom.Wiiu;

internal sealed class LanLive
{
    internal const string OPTION = "--probe-live";
    private const string MARKER = "live";
    internal const int MAX_AGE_MS = 250;
    private const uint NONE = 0;
    private readonly Lock _gate = new();
    private RemotePad _current;
    private uint _pressed;
    private long _updated;

    internal bool Active
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    internal void Start() => Active = true;

    internal PadStep Prepare(PadStep step)
    {
        lock (_gate)
        {
            var live = step.Until == MARKER;
            if (Active != live) _Clear();
            Active = live;
            return live ? step with { Until = null } : step;
        }
    }

    internal void Poll(RemotePad? sample, long now)
    {
        lock (_gate)
        {
            if (!Active) return;

            if (sample == null || now - _updated >= MAX_AGE_MS) _Clear();
            if (sample is not { } pad) return;

            _pressed = BitHelper.Combine(_pressed, BitHelper.Without(pad.Buttons, _current.Buttons));
            _current = pad;
            _updated = now;
        }
    }

    internal RemotePad Take(long now)
    {
        lock (_gate)
        {
            if (now - _updated >= MAX_AGE_MS) _Clear();
            var result = _current with { Buttons = BitHelper.Combine(_current.Buttons, _pressed) };
            _pressed = NONE;
            return result;
        }
    }

    private void _Clear()
    {
        _current = default;
        _pressed = NONE;
    }
}
