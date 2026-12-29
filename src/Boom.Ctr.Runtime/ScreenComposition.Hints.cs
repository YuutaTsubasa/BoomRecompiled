namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private struct HintHeading(uint[] pixels, Rect area) : IPixelVisitor
    {
        public int Left = area.X + area.W, Right = area.X;

        public void Visit(int index)
        {
            int x = area.X + index;
            if (Count(pixels, BOTTOM.W, new(x, area.Y, COLUMN_WIDTH, area.H), _HeadingPixel) == 0) return;

            Left = Math.Min(Left, x);
            Right = Math.Max(Right, x);
        }
    }

    private static readonly Rect EXIT = new(260, 184, 60, 56);
    private static readonly Rect BUBBLE = new(106, 90, 156, 68);
    private static readonly Rect HINT_TEXT = new(80, 66, 176, 104);
    private static readonly Rect HINT_PANEL = new(70, 66, 196, 112);
    private static readonly Rect FIRE_HEADING = new(56, 28, 208, 34), CRYSTAL_HEADING = new(102, 10, 204, 52);
    private static readonly Rect FIRE_FRAME = new(306, 76, 8, 52), CRYSTAL_PAPER = new(302, 134, 10, 20);
    private const int COLUMN_WIDTH = 1, TITLE_PAD = 2, BANNER_INDEX = 1, BAR_TOP = 64, BAR_LEFT = 132, BAR_RIGHT = 615;
    private static readonly Rect THIRD_LINE = new(108, 107, 194, 21), LOWER_LINES = new(108, 128, 194, 30);
    private const int INK_RED = 24, HEADING_TINT = 104, PAPER_SAMPLES = 25, INK_SAMPLES = 4, THIRD_LINE_SPACE = 32, FULL_TEXT_SPACE = 76;
    private const float BAR_SLOPE = .123f;

    private static Layer[] _Stage(uint[] bottom, bool controls)
    {
        if (!FireAndIce && !controls && _SlingshotVisible(bottom)) return SLINGSHOT;

        if (!FireAndIce && _CrystalHintVisible(bottom)) return _Hint(bottom);

        if (controls) return _Portraits(bottom);

        bool text = FireAndIce && Count(bottom, BOTTOM.W, HINT_TEXT, _White) >= TEXT_PIXELS &&
            Count(bottom, BOTTOM.W, HINT_PANEL, static p => !BitHelper.HasAny(p, DARK_MASK), COARSE) > PANEL_PIXELS;
        return text ? _Hint(bottom) : STAGE_ONLY;
    }

    private static bool _StagePromptVisible(uint[] bottom) =>
        !FireAndIce && (_CrystalHintVisible(bottom) || _SlingshotVisible(bottom));

    private static bool _CrystalHintVisible(uint[] bottom) =>
        Count(bottom, BOTTOM.W, EXIT, _Blue) > EXIT_BLUE_MIN &&
        Count(bottom, BOTTOM.W, BUBBLE, static p =>
            _Red(p) > BUBBLE_RED && _Green(p) > BUBBLE_GREEN && _BlueChannel(p) > BUBBLE_BLUE &&
            _Red(p) > _BlueChannel(p) + BUBBLE_WARMTH, COARSE) > BUBBLE_PIXELS;

    private static bool _HeadingPixel(uint p) => _Gold(p) && (FireAndIce || _Red(p) > _BlueChannel(p) + HEADING_TINT);

    private static int _HintSpace(uint[] bottom)
    {
        if (FireAndIce) return EMPTY;

        bool Ink(Rect area) => Count(bottom, BOTTOM.W, area, static p => _Red(p) < INK_RED || _Blue(p)) >= INK_SAMPLES;
        if (Ink(LOWER_LINES)) return FULL_TEXT_SPACE;

        return Ink(THIRD_LINE) ? THIRD_LINE_SPACE : EMPTY;
    }

    private static Layer[] _Hint(uint[] bottom)
    {
        if (FireAndIce ? Count(bottom, BOTTOM.W, FIRE_FRAME, _Gold) == 0 :
            Count(bottom, BOTTOM.W, CRYSTAL_PAPER, static p => _Red(p) > BUBBLE_RED) < PAPER_SAMPLES)
            return STAGE_ONLY;

        bool open = _scene == _detail;
        var area = FireAndIce ? FIRE_HEADING : CRYSTAL_HEADING;
        var heading = new HintHeading(bottom, area);
        PixelTraversal.Apply(ref heading, FIRST_SAMPLE, area.W);
        if (heading.Right <= heading.Left) return HINT_FALLBACK;

        var title = new Rect(heading.Left - TITLE_PAD, area.Y, heading.Right - heading.Left + COLUMN_WIDTH + TITLE_PAD + TITLE_PAD, area.H);
        int extra = _HintSpace(bottom);
        var strip = HINT_STRIP with { Y = HINT_STRIP.Y - extra, H = HINT_STRIP.H + extra };
        var banner = new Layer(true, title, strip, FireAndIce ? Style.FireHint : Style.CrystalHint);
        if (_brief.Length == 0 || _brief[BANNER_INDEX] != banner)
        {
            _brief = [WIDE, banner];
            var detail = HINT_DETAIL.Destination;
            _detail = [WIDE, banner with { Style = FireAndIce ? Style.FireOpen : Style.CrystalOpen },
                HINT_DETAIL with { Destination = detail with { Y = detail.Y - extra } }];
        }

        return open ? _detail : _brief;
    }

    internal static bool ToggleHint(float x, float y)
    {
        var layers = Current;
        if (layers != _brief && layers != _detail) return false;

        var r = Destination(layers[BANNER_INDEX], layers);
        float localX = x - r.X + (y - r.Y - (BAR_TOP + r.H) * HALF) * BAR_SLOPE;
        if (localX < BAR_LEFT || localX >= BAR_RIGHT || y < r.Y + BAR_TOP || y >= r.Y + r.H) return false;

        _scene = layers == _brief ? _detail : _brief;
        return true;
    }
}
