namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    internal static volatile int ViewWidth;
    internal static bool FillStage => ViewWidth >= BOTTOM.W + TOP.W && _scene[0] == WIDE;
    private static bool _Fill(Layer[] layers) => FillStage && layers != LOWER && layers != EXPANDED;

    internal static int StageWidth(int width, ScreenMode mode) => mode == ScreenMode.SideBySide ? width - BOTTOM.W : width;
    internal static float HudOffset => UNIT - (float)ScreenLayout.CANVAS_WIDTH / StageWidth(ViewWidth, Mode);
    internal static float Projection => TOP.W * (float)ScreenLayout.CANVAS_HEIGHT / TOP.H /
        (FillStage ? StageWidth(ViewWidth, Mode) : ScreenLayout.CANVAS_WIDTH);

    internal static Rect Destination(Layer layer, Layer[] layers)
    {
        if (!_Fill(layers)) return layer.Destination;

        var width = ViewWidth;
        if (layers == SIDE && layer.Touch) return layer.Destination with { X = width - BOTTOM.W };

        if (!layer.Touch)
            return new(EMPTY, EMPTY, layers == SIDE ? width - BOTTOM.W : width, ScreenLayout.CANVAS_HEIGHT);

        return Anchor(layer.Destination, width);
    }

    internal static Rect Anchor(Rect source, int width)
    {
        var anchor = WideView.Anchor(source.X + source.W * HALF, source.Y + source.H * HALF, width, ScreenLayout.CANVAS_HEIGHT);
        return source with { X = (int)MathF.Round(anchor.X - source.W * HALF) };
    }
}
