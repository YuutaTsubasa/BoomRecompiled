using System.Globalization;

namespace Boom.Wiiu;

internal readonly record struct PadStep(int Frames, uint Buttons, float Lx, float Ly, float Rx, float Ry,
    bool Capture, string? Until = null, bool CapturePad = false, (float X, float Y)? Touch = null)
{
    private const char FIELD_SEPARATOR = ' ', BUTTON_SEPARATOR = ',', WAIT_PREFIX = '@';
    private const string CAPTURE_TV = "*", CAPTURE_PAD = "**", TOUCH = "touch", IDLE = ".";
    private const int COMMAND = 1, FIRST_X = 2, FIRST_Y = 3, SECOND_X = 4, SECOND_Y = 5;
    private const int COMMAND_FIELDS = 2, ONE_PAIR_FIELDS = 4, BOTH_STICKS_FIELDS = 6;
    private const float CENTER = 0, FULL_AXIS = 1;
    private const uint NO_BUTTONS = 0;

    internal static PadStep Parse(string line, Func<string, uint> resolve)
    {
        var fields = line.Split(FIELD_SEPARATOR, StringSplitOptions.RemoveEmptyEntries);
        var capture = fields.Length > 0 && fields[^1] is CAPTURE_TV or CAPTURE_PAD;
        var count = capture ? fields.Length - 1 : fields.Length;
        if (count is not (COMMAND_FIELDS or ONE_PAIR_FIELDS or BOTH_STICKS_FIELDS) ||
            !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int frames) || frames <= 0)
            throw new FormatException("Expected frames buttons [lx ly [rx ry]] [*].");

        var command = fields[COMMAND];
        var step = new PadStep(frames, NO_BUTTONS, CENTER, CENTER, CENTER, CENTER,
            capture, CapturePad: fields[^1] == CAPTURE_PAD);
        if (command.StartsWith(WAIT_PREFIX)) return step with { Until = _WaitTarget(command, count) };

        if (command == TOUCH) return step with { Touch = _Touch(fields, count) };

        var buttons = command == IDLE ? NO_BUTTONS : command.Split(BUTTON_SEPARATOR)
            .Aggregate(NO_BUTTONS, (mask, name) => BitHelper.Combine(mask, resolve(name)));
        return step with
        {
            Buttons = buttons,
            Lx = _Axis(fields, count, FIRST_X),
            Ly = _Axis(fields, count, FIRST_Y),
            Rx = _Axis(fields, count, SECOND_X),
            Ry = _Axis(fields, count, SECOND_Y)
        };
    }

    private static string _WaitTarget(string command, int count)
    {
        const int prefixLength = 1;
        const char slash = '/', backslash = '\\';
        var name = command[prefixLength..];
        if (count != COMMAND_FIELDS || name.Length == 0 || name.Contains(slash) || name.Contains(backslash))
            throw new FormatException("Expected @filename without a directory.");

        return name;
    }

    private static float _Axis(string[] fields, int count, int index)
    {
        if (index >= count) return CENTER;

        float value = float.Parse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture);
        return value is >= -FULL_AXIS and <= FULL_AXIS ? value : throw new FormatException("Invalid stick axis.");
    }

    private static (float X, float Y) _Touch(string[] fields, int count)
    {
        var x = _Axis(fields, count, FIRST_X);
        var y = _Axis(fields, count, FIRST_Y);
        if (count != ONE_PAIR_FIELDS || !VpadTouch.InBounds(x, y))
            throw new FormatException("Expected touch x y with coordinates in [0, 1).");

        return (x, y);
    }
}

internal sealed class StepClock
{
    private string? _awaited;
    private long _end;

    internal void Begin(int frame, PadStep step)
    {
        _end = (long)frame + step.Frames;
        Volatile.Write(ref _awaited, step.Until);
    }

    internal void Opened(string path)
    {
        var target = Volatile.Read(ref _awaited);
        if (target == null || !Path.GetFileName(path).Equals(target, StringComparison.OrdinalIgnoreCase)) return;

        Interlocked.CompareExchange(ref _awaited, null, target);
    }

    internal bool Done(int frame, PadStep step)
    {
        if (step.Until == null) return frame >= _end;

        if (Volatile.Read(ref _awaited) == null) return true;

        if (frame >= _end) throw new TimeoutException($"No open of {step.Until} within {step.Frames} frames.");

        return false;
    }
}
