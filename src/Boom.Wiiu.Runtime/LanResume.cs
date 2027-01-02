using System.Globalization;

namespace Boom.Wiiu;

internal sealed class LanResume
{
    private const byte UNKNOWN = 0, PAUSED = 1, RUNNING = 2, READY = 3, ANCHORED = 4;
    internal const int MAX_EXTRA = 8;
    private const int NONE = 0, MARKER_FRAMES = 1, FIRST_ADVANCE = 1;
    private const string MARKER = "resume", ADVANCING = "advancing";
    private const string INVALID = "Lost LAN resume alignment.";
    private const string TRACE = "[resume-v1] {0} {1} extra={2}";
    private const string TOGETHER = "together", EARLY = "early", LATE = "late";
    private static readonly uint DIRECTIONS = BitHelper.Combine(
        BitHelper.Combine(VpadButtons.LEFT, VpadButtons.RIGHT), BitHelper.Combine(VpadButtons.UP, VpadButtons.DOWN));
    private bool _armed;
    private int _extra, _skipped;

    internal bool Waiting { get; private set; }

    internal PadStep Prepare(PadStep step)
    {
        if (step.Until != MARKER) return step;

        if (!_armed || Waiting || step.Frames != MARKER_FRAMES) throw new InvalidDataException(INVALID);

        Waiting = true;
        return step with { Until = null };
    }

    internal int? WaitForStep(int swap, int steps, bool neutral, Stream stream, Action<string> log)
    {
        if (!Waiting || !neutral || steps is < NONE or > FIRST_ADVANCE) throw new InvalidDataException(INVALID);

        if (steps == NONE) return _Skip();

        stream.WriteByte(ANCHORED);
        if (stream.ReadByte() != ANCHORED) throw new InvalidDataException(INVALID);

        Waiting = false;
        return _Complete(swap - _skipped, ADVANCING, log);
    }

    internal static bool CanHold((RemotePad Host, RemotePad Guest) pair, bool? paused, int steps)
    {
        if (paused == null || steps != (paused.Value ? NONE : FIRST_ADVANCE)) return false;

        return _MovementOnly(pair.Host) && _MovementOnly(pair.Guest);
    }

    private static bool _MovementOnly(RemotePad pad) =>
        pad.Rx == NONE && pad.Ry == NONE && BitHelper.Without(pad.Buttons, DIRECTIONS) == NONE;

    internal int? Tick(int swap, bool? paused, bool canWait, Stream stream, Action<string> log)
    {
        var tick = swap - _skipped;
        if (_extra != NONE)
        {
            if (!canWait || paused == null) throw new InvalidDataException(INVALID);

            if (paused.Value) return _Skip();

            stream.WriteByte(READY);
            return _Complete(tick, LATE, log);
        }

        var state = paused switch { true => PAUSED, false => RUNNING, null => UNKNOWN };
        stream.WriteByte(state);
        var peer = stream.ReadByte();
        if (peer is not (UNKNOWN or PAUSED or RUNNING)) throw new InvalidDataException(INVALID);

        if (state == PAUSED && peer == PAUSED)
        {
            _armed = true;
            return tick;
        }

        return _armed ? _Align(tick, state, peer, canWait, stream, log) : tick;
    }

    private int? _Align(int tick, byte state, int peer, bool canWait, Stream stream, Action<string> log)
    {
        if (state == UNKNOWN || peer == UNKNOWN) throw new InvalidDataException(INVALID);

        if (state == peer) return _Complete(tick, TOGETHER, log);

        if (!canWait) throw new InvalidDataException(INVALID);

        if (state == PAUSED) return _Skip();

        if (stream.ReadByte() != READY) throw new InvalidDataException(INVALID);

        return _Complete(tick, EARLY, log);
    }

    private int? _Skip()
    {
        if (_extra >= MAX_EXTRA) throw new InvalidDataException(INVALID);

        _extra++;
        _skipped++;
        return null;
    }

    private int _Complete(int tick, string role, Action<string> log)
    {
        log(string.Format(CultureInfo.InvariantCulture, TRACE, tick, role, _extra));
        _armed = false;
        _extra = NONE;
        return tick;
    }
}
