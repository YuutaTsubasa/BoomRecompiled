namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    internal static (float X, float Y, float Scale) Fit(int width, int height, Layer[] layers)
    {
        if (layers == LINK) return ScreenLayout.Fit(width, height, TOP.W, TOP.H + BOTTOM.H);

        if (_WidePause(layers) || _Fill(layers)) return ScreenLayout.Fit(width, height, ViewWidth, ScreenLayout.CANVAS_HEIGHT);

        if (layers == UPPER) return ScreenLayout.Fit(width, height, TOP.W, TOP.H);

        return layers == LOWER ? ScreenLayout.Fit(width, height, BOTTOM.W, BOTTOM.H) : ScreenLayout.Fit(width, height);
    }

    internal const int ORIGINAL_WIDTH = 0;
    internal static volatile int ViewWidth = ORIGINAL_WIDTH;
    internal static bool FillStage => !Linked && ViewWidth >= BOTTOM.W + TOP.W && _scene[0] == WIDE;
    private static bool _Fill(Layer[] layers) => FillStage && layers != LINK && layers != LOWER && layers != EXPANDED;

    internal static int StageWidth(int width, ScreenMode mode) => mode == ScreenMode.SideBySide ? width - BOTTOM.W : width;
    internal static float HudOffset => UNIT - (float)ScreenLayout.CANVAS_WIDTH / StageWidth(ViewWidth, Mode);
    internal static float Projection => TOP.W * (float)ScreenLayout.CANVAS_HEIGHT / TOP.H /
        (FillStage ? StageWidth(ViewWidth, Mode) : ScreenLayout.CANVAS_WIDTH);

    private static bool _WidePause(Layer[] layers) => _PauseLayout(layers) && ViewWidth > ScreenLayout.CANVAS_WIDTH;

    internal static Rect Destination(Layer layer, Layer[] layers)
    {
        if (_WidePause(layers))
        {
            const float rightAnchor = .75f;
            var extra = ViewWidth - ScreenLayout.CANVAS_WIDTH;
            return layer.Touch ? layer.Destination with { X = layer.Destination.X + (int)(rightAnchor * extra) }
                : layer.Destination with { W = ViewWidth };
        }

        if (!_Fill(layers)) return layer.Destination;

        var width = ViewWidth;
        if (layer.Style == Style.HintArt) return layer.Destination;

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
