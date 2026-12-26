namespace Boom;

internal readonly record struct VideoOptions(bool Wide, int Rate)
{
    internal const string WIDE_OPTION = "--widescreen", RATE_OPTION = "--interpolate";
    internal const int NATIVE = 0, STANDARD = 60, HIGH = 120;
    private static readonly VideoOptions CURRENT = Parse(GameLaunch.Arguments);
    internal static bool Widescreen => CURRENT.Wide;
    internal static int TargetFps => CURRENT.Rate;

    internal static VideoOptions Parse(string[] args)
    {
        var index = Array.IndexOf(args, RATE_OPTION);
        var rate = index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var fps)
            && fps is STANDARD or HIGH ? fps : NATIVE;
        return new(args.Contains(WIDE_OPTION), rate);
    }

    private static readonly int[] RATES = [NATIVE, STANDARD, HIGH];
    internal VideoOptions ChangeRate(int delta)
    {
        var index = Array.IndexOf(RATES, Rate);
        return this with { Rate = RATES[(index + delta + RATES.Length) % RATES.Length] };
    }

    internal void Append(ICollection<string> args)
    {
        if (Wide) args.Add(WIDE_OPTION);
        if (Rate is not (STANDARD or HIGH)) return;

        args.Add(RATE_OPTION);
        args.Add(Rate.ToString());
    }
}

internal readonly record struct WideView(float X, float Y, float Scale, float Width, float Height)
{
    private const float BASE_WIDTH = ScreenLayout.CANVAS_WIDTH, BASE_HEIGHT = ScreenLayout.CANVAS_HEIGHT;
    private const float ORIGIN = 0, FULL = 1;
    private const float HALF = .5f, THIRD = 1f / 3f;

    internal static WideView Fit(int width, int height) => Fit(width, height, VideoOptions.Widescreen);

    internal static WideView Fit(int width, int height, bool wide)
    {
        if (wide && width > 0 && height > 0)
            return new(ORIGIN, ORIGIN, height / BASE_HEIGHT, width * BASE_HEIGHT / height, BASE_HEIGHT);

        var fit = ScreenLayout.Fit(width, height);
        return new(fit.X, fit.Y, fit.Scale, BASE_WIDTH, BASE_HEIGHT);
    }

    internal static (float X, float Y) Anchor(float x, float y, float width, float height)
    {
        var extra = width - BASE_WIDTH;
        var dx = x < BASE_WIDTH * THIRD
            ? ORIGIN
            : x > BASE_WIDTH * (FULL - THIRD)
                ? extra
                : extra * HALF;
        return (x + dx, y < BASE_HEIGHT * HALF ? y : y + height - BASE_HEIGHT);
    }
}
