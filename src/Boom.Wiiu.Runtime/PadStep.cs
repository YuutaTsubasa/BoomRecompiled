using System.Globalization;

namespace Boom.Wiiu;

// Inputs last for the specified number of presentations. An event wait ends
// early on the next matching open and fails closed on timeout.
internal readonly record struct PadStep(int Frames, uint Buttons, float Lx, float Ly, float Rx, float Ry,
    bool Capture, string? Until = null, bool CapturePad = false, (float X, float Y)? Touch = null)
{
    internal static PadStep Parse(string line, Func<string, uint> resolve)
    {
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var capture = fields.Length > 0 && fields[^1] is "*" or "**";
        bool pad = capture && fields[^1] == "**";
        int count = fields.Length - (capture ? 1 : 0);
        if (count is not (2 or 4 or 6) ||
            !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int frames) || frames <= 0)
            throw new FormatException("Expected frames buttons [lx ly [rx ry]] [*].");

        if (fields[1].StartsWith('@'))
        {
            string name = fields[1][1..];
            if (count != 2 || name.Length == 0 || name.Contains('/') || name.Contains('\\'))
                throw new FormatException("Expected @filename without a directory.");
            return new(frames, 0, 0, 0, 0, 0, capture, name, pad);
        }

        float Axis(int index)
        {
            if (index >= count) return 0;
            float value = float.Parse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture);
            return value is >= -1 and <= 1 ? value : throw new FormatException("Invalid stick axis.");
        }

        if (fields[1] == "touch")
        {
            float x = Axis(2), y = Axis(3);
            if (count != 4 || x is < 0 or >= 1 || y is < 0 or >= 1)
                throw new FormatException("Expected touch x y with coordinates in [0, 1).");
            return new(frames, 0, 0, 0, 0, 0, capture, CapturePad: pad, Touch: (x, y));
        }

        uint mask = 0;
        if (fields[1] != ".")
            foreach (string name in fields[1].Split(',')) mask |= resolve(name);

        return new(frames, mask, Axis(2), Axis(3), Axis(4), Axis(5), capture, CapturePad: pad);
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
        if (target != null && Path.GetFileName(path).Equals(target, StringComparison.OrdinalIgnoreCase))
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
