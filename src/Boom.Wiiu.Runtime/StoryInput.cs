namespace Boom.Wiiu;

internal sealed class StoryInput
{
    private readonly Queue<PadStep> _steps = new();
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
        string[]? lines;
        bool paused = false;
        try
        {
            lines = StepFile.Read(file, () =>
            {
                MenuStartup.PauseGame(true);
                paused = true;
                Log.Write($"[story] waiting {file} at {frame}");
            }, () => Threads.HasExited);
        }
        finally { if (paused) MenuStartup.PauseGame(false); }
        if (lines == null) return false;
        if (lines is ["stop"])
        {
            Log.Write($"[story] stopped at {frame}");
            Threads.Exit(0);
            return false;
        }
        foreach (var line in lines) _steps.Enqueue(PadStep.Parse(line, _Button));
        if (_steps.Count == 0) throw new FormatException("Empty input batch.");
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
            Misc.Touch = step.Touch is { } point ? Display.PackTouch(point.X, point.Y) : 0;
            Misc.SetSticks(step.Lx, step.Ly, step.Rx, step.Ry);
        }
        catch (Exception ex)
        {
            Log.Write($"[story] failed at {frame}: {ex.Message}");
            Threads.Exit(Display.DISPLAY_ERROR);
        }
    }
}
