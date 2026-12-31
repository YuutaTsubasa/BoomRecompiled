namespace Boom;

internal readonly record struct VideoOptions(bool Wide, int Rate, bool DoubleTv = false, bool DoubleShadows = false)
{
    internal const string WIDE_OPTION = "--widescreen", RATE_OPTION = "--interpolate";
    internal const string TV_OPTION = "--tv-scale", SHADOW_OPTION = "--shadow-scale";
    private const string DOUBLE = "2";
    private const int ORIGINAL_SCALE = 1, DOUBLE_SCALE = 2;
    internal static int TvScale => CURRENT.DoubleTv ? DOUBLE_SCALE : ORIGINAL_SCALE;
    internal static int ShadowScale => CURRENT.DoubleShadows ? DOUBLE_SCALE : ORIGINAL_SCALE;
    internal const int NATIVE = 0, STANDARD = 60, HIGH = 120;
    private static readonly VideoOptions CURRENT = Parse(GameLaunch.Arguments);
    internal static bool Widescreen => LiveOptions.Current.Wide;
    internal static int TargetFps => LiveOptions.Current.InterpolationRate;

    internal static VideoOptions Parse(string[] args)
    {
        var index = Array.IndexOf(args, RATE_OPTION);
        var rate = index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var fps)
            && fps is STANDARD or HIGH ? fps : NATIVE;
        bool Twice(string option)
        {
            var at = Array.IndexOf(args, option);
            return at >= 0 && at + 1 < args.Length && args[at + 1] == DOUBLE;
        }

        return new(args.Contains(WIDE_OPTION), rate, Twice(TV_OPTION), Twice(SHADOW_OPTION));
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
        if (DoubleTv) { args.Add(TV_OPTION); args.Add(DOUBLE); }

        if (DoubleShadows) { args.Add(SHADOW_OPTION); args.Add(DOUBLE); }

        if (Rate is not (STANDARD or HIGH)) return;

        args.Add(RATE_OPTION);
        args.Add(Rate.ToString());
    }
}

internal enum RunSpeed { Off, X125, X150, X175, X200 }

internal static class RunSpeeds
{
    internal const int COUNT = (int)RunSpeed.X200 + 1;
    private const string LEGACY = "True", OFF = "OFF", SUFFIX = "x";
    private static readonly string[] VALUES = [OFF, "1.25", "1.5", "1.75", "2"];
    internal static string Value(this RunSpeed speed) => VALUES[(int)speed];
    internal static string Label(this RunSpeed speed) => speed == RunSpeed.Off ? OFF : speed.Value() + SUFFIX;
    internal static RunSpeed Next(this RunSpeed speed) => (RunSpeed)(((int)speed + 1) % COUNT);
    internal static double Multiplier(this RunSpeed speed)
    {
        const double normal = 1, step = .25;
        return normal + step * (int)speed;
    }

    internal static RunSpeed Parse(string? value)
    {
        if (string.Equals(value, LEGACY, StringComparison.OrdinalIgnoreCase)) return RunSpeed.X125;

        var index = Array.IndexOf(VALUES, value);
        return index < 0 ? RunSpeed.Off : (RunSpeed)index;
    }

    internal static RunSpeed Read(string[] args, string option)
    {
        var index = Array.IndexOf(args, option);
        if (index < 0) return RunSpeed.Off;

        const string prefix = "--";
        if (index + 1 == args.Length || args[index + 1].StartsWith(prefix, StringComparison.Ordinal))
            return option == LiveOptions.HUB ? RunSpeed.X125 : RunSpeed.Off;

        return Parse(args[index + 1]);
    }
}

internal readonly record struct LiveOptions(bool Wide, int Rate, RunSpeed FasterHub, bool KnucklesFix,
    RunSpeed FasterStage = RunSpeed.Off, bool Native60 = false)
{
    private sealed class Snapshot(LiveOptions options)
    {
        internal readonly LiveOptions Value = options;
    }

    internal const string HUB = "--faster-hub", STAGE = "--faster-stage", KNUCKLES = "--knuckles-jump-fix";
    internal const string NATIVE_60 = "--native-60";
    internal int InterpolationRate => Native60 ? VideoOptions.NATIVE : Rate;
    private static volatile Snapshot _current = new(Parse(GameLaunch.Arguments));
    internal static LiveOptions Current
    {
        get => _current.Value;
        set => _current = new(value);
    }

    internal static LiveOptions Parse(string[] args)
    {
        var video = VideoOptions.Parse(args);
        return new(video.Wide, video.Rate, RunSpeeds.Read(args, HUB), args.Contains(KNUCKLES),
            RunSpeeds.Read(args, STAGE), args.Contains(NATIVE_60));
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
