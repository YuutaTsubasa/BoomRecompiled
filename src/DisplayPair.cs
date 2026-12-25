namespace Boom;

internal readonly record struct DisplayPair(int Main, int Touch)
{
    internal const string SETTINGS = "BOOM_DISPLAY_SETTINGS", EXTENSION = ".displays";
    private const int AUTO = 0, FIRST = 1, SECOND = 2;
    private const string TEMP = ".tmp";

    internal static DisplayPair Load(string? path)
    {
        if (path == null) return default;

        try
        {
            var values = File.ReadAllLines(path);
            if (values is [var top, var bottom] && int.TryParse(top, out var main) && int.TryParse(bottom, out var touch)
                && main >= AUTO && touch >= AUTO && main != touch) return new(main, touch);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        return default;
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path + TEMP, [Main.ToString(), Touch.ToString()]);
        File.Move(path + TEMP, path, true);
    }

    private static int _Available(int number, int count) => number > AUTO && number <= count ? number : AUTO;

    internal DisplayPair Adjust(bool touch, int delta, int count)
    {
        var active = _Available(touch ? Touch : Main, count);
        var other = _Available(touch ? Main : Touch, count);
        var options = count + FIRST;
        var next = (active + delta + options) % options;
        if (next != AUTO && next == other) other = active;
        return touch ? new(other, next) : new(next, other);
    }

    private static int _Other(int preferred, int taken) =>
        preferred != AUTO && preferred != taken
            ? preferred
            : taken == FIRST
                ? SECOND
                : FIRST;

    internal DisplayPair Resolve(int count, int current, int secondary = AUTO)
    {
        if (count < SECOND) return default;

        var main = _Available(Main, count);
        var touch = _Available(Touch, count);
        if (main == AUTO) main = _Other(_Available(current, count), touch);
        if (touch == AUTO || touch == main) touch = _Other(_Available(secondary, count), main);
        return new(main, touch);
    }

    internal DisplayPair Swap(int count, int current)
    {
        if (count < SECOND) return this;

        var resolved = Resolve(count, current);
        return new(resolved.Touch, resolved.Main);
    }
}
