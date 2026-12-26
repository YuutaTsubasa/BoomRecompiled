namespace Boom.Wiiu;

internal sealed class StoryInput
{
    private Queue<PadStep> _steps = new();
    private readonly bool _interactive = GameLaunch.Arguments.Contains("--retry-step-input");
    private readonly StepClock _clock = new();
    private int _batch;
    private PadStep _current;

    internal void Opened(string path) => _clock.Opened(path);

    private static uint _Button(string name)
    {
        uint bit = Display.ButtonByName(name);
        if (bit >= 0x01000000) throw new FormatException("Use numeric stick axes.");
        return bit;
    }

    private bool _ReadBatch(int frame)
    {
        string file = $"step-{++_batch:D5}.txt";
        Queue<PadStep>? steps;
        bool paused = false;
        try
        {
            steps = StepFile.Read(file, _Button, () =>
            {
                MenuStartup.PauseGame(true);
                paused = true;
                Log.Write($"[story] waiting {file} at {frame}");
            }, () => Threads.HasExited, _interactive ?
                reason => Log.Write($"[story] rejected {file} at {frame}: {reason}") : null);
        }
        finally { if (paused) MenuStartup.PauseGame(false); }
        if (steps == null) return false;
        if (steps.Count == 0)
        {
            Log.Write($"[story] stopped at {frame}");
            Threads.Exit(0);
            return false;
        }
        _steps = steps;
        Log.Write($"[story] applying {file} at {frame}");
        return true;
    }

    internal void Advance(int frame, Action<bool> capture)
    {
        try
        {
            if (!_clock.Done(frame, _current)) return;
            if (_current.Capture) capture(_current.CapturePad);
            if (_steps.Count == 0 && !_ReadBatch(frame)) return;

            var step = _steps.Dequeue();
            _current = step with { Capture = step.Capture || _steps.Count == 0 };
            _clock.Begin(frame, step);
            Misc.ScriptButtons = step.Buttons;
            Misc.Touch = step.Touch is { } point ? VpadTouch.Pack(point.X, point.Y) : 0;
            Misc.SetSticks(step.Lx, step.Ly, step.Rx, step.Ry);
        }
        catch (Exception ex)
        {
            Log.Write($"[story] failed at {frame}: {ex.Message}");
            Threads.Exit(Display.DISPLAY_ERROR);
        }
    }
}
