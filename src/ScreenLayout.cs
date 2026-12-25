namespace Boom;

internal enum ScreenMode { Single, Inset, SideBySide, Windows, DualFullscreen }

internal static class ScreenLayout
{
    internal const int CANVAS_WIDTH = 1280, CANVAS_HEIGHT = 720;
    internal const string LAYOUT_OPTION = "--layout";
    private const string INSET_LABEL = "Picture in Picture", SIDE_LABEL = "Side by Side", SINGLE_LABEL = "Single Screen";
    private const string WINDOWS_LABEL = "Two Windows", DUAL_LABEL = "Dual Fullscreen";
    private const int FORWARD = 1;
    private const float HALF = .5f;
    private static readonly int MODE_COUNT = OperatingSystem.IsAndroid()
        ? (int)ScreenMode.Windows : Enum.GetValues<ScreenMode>().Length;

    public static ScreenMode Parse(string? value, ScreenMode fallback = ScreenMode.Single) =>
        Enum.TryParse<ScreenMode>(value, true, out var mode) && Enum.IsDefined(mode) ? mode : fallback;

    public static ScreenMode FromArguments(ScreenMode fallback)
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, LAYOUT_OPTION);
        return i < 0 || i + 1 >= args.Length ? fallback : Parse(args[i + 1], fallback);
    }

    public static ScreenMode Next(this ScreenMode mode, int delta = FORWARD) =>
        (ScreenMode)(((int)mode + delta + MODE_COUNT) % MODE_COUNT);

    public static string Label(this ScreenMode mode) => mode switch
    {
        ScreenMode.Inset => INSET_LABEL,
        ScreenMode.SideBySide => SIDE_LABEL,
        ScreenMode.Windows => WINDOWS_LABEL,
        ScreenMode.DualFullscreen => DUAL_LABEL,
        _ => SINGLE_LABEL
    };

    internal const string FULLSCREEN_SUFFIX = "-fullscreen";

    public static bool Separate(this ScreenMode mode) => mode is ScreenMode.Windows or ScreenMode.DualFullscreen;

    public static (float X, float Y, float Scale) Fit(int width, int height, int contentWidth = CANVAS_WIDTH,
        int contentHeight = CANVAS_HEIGHT)
    {
        var scale = Math.Min((float)width / contentWidth, (float)height / contentHeight);
        return ((width - contentWidth * scale) * HALF, (height - contentHeight * scale) * HALF, scale);
    }
}
