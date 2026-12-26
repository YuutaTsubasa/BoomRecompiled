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
        if (!File.Exists(file))
        {
            MenuStartup.PauseGame(true);
            try
            {
                Log.Write($"[story] waiting {file} at {frame}");
                var deadline = Environment.TickCount64 + 300_000;
                while (!File.Exists(file))
                {
                    if (Threads.HasExited) return false;
                    if (Environment.TickCount64 >= deadline) throw new TimeoutException(file);
                    Thread.Sleep(25);
                }
            }
            finally { MenuStartup.PauseGame(false); }
        }
        var lines = File.ReadAllLines(file);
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

    internal void Advance(int frame, Action capture)
    {
        try
        {
            if (!_clock.Done(frame, _current)) return;
            if (_current.Capture) capture();
            if (_steps.Count == 0 && !_ReadBatch(frame)) return;

            var step = _steps.Dequeue();
            _current = step with { Capture = step.Capture || _steps.Count == 0 };
            _clock.Begin(frame, step);
            Misc.ScriptButtons = step.Buttons;
            Misc.SetSticks(step.Lx, step.Ly, step.Rx, step.Ry);
        }
        catch (Exception ex)
        {
            Log.Write($"[story] failed at {frame}: {ex.Message}");
            Threads.Exit(Display.DISPLAY_ERROR);
        }
    }
}
