namespace Boom.Wiiu;

internal sealed class StoryInput
{
    private const string RETRY_INPUT = "--retry-step-input", STEP_FILE = "step-{0:D5}.txt";
    private const string WAITING = "[story] waiting {0} at {1}", REJECTED = "[story] rejected {0} at {1}: {2}";
    private const string STOPPED = "[story] stopped at {0}", APPLYING = "[story] applying {0} at {1}";
    private const string FAILED = "[story] failed at {0}: {1}";
    private const int SUCCESS = 0;
    private const uint FIRST_STICK_BIT = 0x01000000;

    private Queue<PadStep> _steps = new();
    private readonly bool _interactive = GameLaunch.Arguments.Contains(RETRY_INPUT);
    private readonly StepClock _clock = new();
    private readonly Lazy<LanProbe?> _lan;
    private int _batch, _swap;
    private PadStep _current;

    internal LanSession? Session { get; } = LanSession.Create();
    internal LanLive? Live { get; } = LanSession.Requested || GameLaunch.Arguments.Contains(LanLive.OPTION) ? new() : null;

    internal StoryInput() => _lan = new(() => LanProbe.Open(_interactive, Live, Session));

    internal void Play()
    {
        const string failed = "[lan] Session ended at swap {0} ({1}).";
        if (Threads.HasExited) return;

        try
        {
            var lan = _lan.Value!;
            if (lan.Tick(++_swap) is { } tick) lan.Advance(tick, default(PadStep));
        }
        catch (Exception ex)
        {
            if (Threads.HasExited) return;

            Log.Write(string.Format(failed, _swap, ex.GetType().Name));
            Threads.Exit(LanRoom.FAILURE);
        }
    }

    internal void Opened(string path) => _clock.Opened(path);

    private static uint _Button(string name)
    {
        uint bit = Display.ButtonByName(name);
        if (bit >= FIRST_STICK_BIT) throw new FormatException("Use numeric stick axes.");

        return bit;
    }

    private bool _ReadBatch(int frame)
    {
        string file = string.Format(STEP_FILE, ++_batch);
        Queue<PadStep>? steps;
        bool paused = false;
        try
        {
            steps = StepFile.Read(file, _Button, () =>
            {
                MenuStartup.PauseGame(true);
                paused = true;
                Log.Write(string.Format(WAITING, file, frame));
            }, () => Threads.HasExited, _interactive ?
                reason => Log.Write(string.Format(REJECTED, file, frame, reason)) : null);
        }
        finally { if (paused) MenuStartup.PauseGame(false); }

        if (steps == null) return false;

        if (steps.Count == 0)
        {
            _lan.Value?.Advance(frame, null);
            _lan.Value?.Dispose();
            Log.Write(string.Format(STOPPED, frame));
            Threads.Exit(SUCCESS);
            return false;
        }

        _steps = steps;
        Log.Write(string.Format(APPLYING, file, frame));
        return true;
    }

    private PadStep _Next(LanProbe? lan)
    {
        var step = _steps.Dequeue();
        return lan?.Prepare(step) ?? step;
    }

    internal void Advance(int frame, Action<bool> capture)
    {
        if (Threads.HasExited) return;

        try
        {
            var lan = _lan.Value;
            if (lan != null)
            {
                if (lan.Tick(frame) is not { } tick) return;

                frame = tick;
            }

            if (!_clock.Done(frame, _current))
            {
                lan?.Advance(frame, _current);
                return;
            }

            if (_current.Capture) capture(_current.CapturePad);
            if (_steps.Count == 0 && !_ReadBatch(frame)) return;

            var step = _Next(lan);
            _current = step with { Capture = step.Capture || _steps.Count == 0 };
            _clock.Begin(frame, step);
            if (lan != null)
            {
                lan.Advance(frame, step);
                return;
            }

            Misc.ScriptButtons = step.Buttons;
            Misc.Touch = step.Touch is { } point ? VpadTouch.Pack(point.X, point.Y) : VpadTouch.RELEASED;
            Misc.SetSticks(step.Lx, step.Ly, step.Rx, step.Ry);
        }
        catch (Exception ex)
        {
            if (_lan.IsValueCreated) _lan.Value?.Dispose();
            Log.Write(string.Format(FAILED, frame, ex.Message));
            Threads.Exit(Display.DISPLAY_ERROR);
        }
    }
}
