namespace Boom.Launcher;

internal readonly record struct PickerLayout(int Width, int Height)
{
    private const int HALVES = 2;
    public const int FOOTER = 648;
    public int Left => (Width - ScreenLayout.CANVAS_WIDTH) / HALVES;
    public int Top => (Height - ScreenLayout.CANVAS_HEIGHT) / HALVES;
    public int FooterOffset => Height - ScreenLayout.CANVAS_HEIGHT;

    public static PickerLayout FromOutput(int width, int height)
    {
        var (_, _, scale) = ScreenLayout.Fit(width, height);
        return new((int)MathF.Round(width / scale), (int)MathF.Round(height / scale));
    }

    public float PanelEdge(float x) => MathF.Round(x * Width / ScreenLayout.CANVAS_WIDTH);

    public (float X, float Y) Pointer(float x, float y, bool panels)
    {
        if (y >= FOOTER + FooterOffset) return (x - Left, y - FooterOffset);

        if (panels) return (x * ScreenLayout.CANVAS_WIDTH / Width, y * FOOTER / (FOOTER + FooterOffset));

        return (x - Left, y - Top >= FOOTER ? ScreenLayout.CANVAS_HEIGHT : y - Top);
    }
}
