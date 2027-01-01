namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private struct HintHeading(uint[] pixels, Rect area) : IPixelVisitor
    {
        public int Left = area.X + area.W, Right = area.X;

        public void Visit(int index)
        {
            var x = area.X + index;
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
    private static readonly Rect CRYSTAL_ART = new(252, 4, 60, 60);
    private static readonly Rect ART_CENTER = new(260, 17, 40, 36);
    private static readonly Rect DIALOG_LEFT = new(32, 76, 26, 60), DIALOG_RIGHT = new(262, 76, 26, 60);
    private const int DIALOG_GOLD = 34;
    private const int FIRE_TEXT_LEFT = 108, FIRE_TEXT_WIDTH = 180;
    private static readonly Rect FIRE_EXTRA = new(FIRE_TEXT_LEFT, 116, FIRE_TEXT_WIDTH, 21);
    private const int ART_INK = 72, ART_TINT = 22, ART_PIXELS = 48, ART_MIN_LIGHT = 16;
    private const int BADGE_SIZE = 72, BADGE_X = 550, BADGE_GAP = 8;
    private const int FIRE_THIRD_SPACE = 56, FIRE_EXTRA_SPACE = 94;
    private static readonly Rect FIRE_LOWER = new(FIRE_TEXT_LEFT, 137, FIRE_TEXT_WIDTH, 34);
    private static readonly Rect FIRE_FRAME = new(306, 76, 8, 52), CRYSTAL_PAPER = new(302, 134, 10, 20);
    private const int COLUMN_WIDTH = 1, TITLE_PAD = 2, BANNER_INDEX = 1, BAR_TOP = 64, BAR_LEFT = 132, BAR_INSET = 7;
    private static readonly Rect THIRD_LINE = new(108, 107, 194, 21), LOWER_LINES = new(108, 128, 194, 30);
    private const int INK_RED = 24, HEADING_TINT = 104, PAPER_SAMPLES = 25, INK_SAMPLES = 4, THIRD_LINE_SPACE = 32, FULL_TEXT_SPACE = 76;
    private const float BAR_SLOPE = .123f;

    private static Layer[] _Stage(uint[] bottom, bool controls)
    {
        if (!FireAndIce && !controls && _SlingshotVisible(bottom)) return SLINGSHOT;

        if (!FireAndIce && _CrystalHintVisible(bottom)) return _Hint(bottom);

        if (controls) return _Portraits(bottom);

        if (!FireAndIce || !_FireTextVisible(bottom)) return STAGE_ONLY;

        return _FireDialogVisible(bottom) ? StageHud.FIRE_DIALOG : _Hint(bottom);
    }

    private static bool _FireTextVisible(uint[] bottom) =>
        Count(bottom, BOTTOM.W, HINT_TEXT, _White) >= TEXT_PIXELS &&
        Count(bottom, BOTTOM.W, HINT_PANEL, static p => !BitHelper.HasAny(p, DARK_MASK), COARSE) > PANEL_PIXELS;

    private static bool _FireDialogVisible(uint[] bottom) =>
        Count(bottom, BOTTOM.W, DIALOG_LEFT, _Gold) >= DIALOG_GOLD &&
        Count(bottom, BOTTOM.W, DIALOG_RIGHT, _Gold) >= DIALOG_GOLD;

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
        if (FireAndIce)
        {
            if (Count(bottom, BOTTOM.W, FIRE_LOWER, _White) >= INK_SAMPLES) return FIRE_EXTRA_SPACE;

            return Count(bottom, BOTTOM.W, FIRE_EXTRA, _White) >= INK_SAMPLES ? FIRE_THIRD_SPACE : EMPTY;
        }

        bool Ink(Rect area) => Count(bottom, BOTTOM.W, area, static p => _Red(p) < INK_RED || _Blue(p)) >= INK_SAMPLES;
        if (Ink(LOWER_LINES)) return FULL_TEXT_SPACE;

        return Ink(THIRD_LINE) ? THIRD_LINE_SPACE : EMPTY;
    }

    private static bool _HasHeaderArt(uint[] bottom) => !FireAndIce &&
        Count(bottom, BOTTOM.W, ART_CENTER, static pixel => _Red(pixel) is > ART_MIN_LIGHT and < ART_INK ||
            _BlueChannel(pixel) > _Green(pixel) + ART_TINT || _Green(pixel) > _Red(pixel) + ART_TINT) >= ART_PIXELS;

    private static Rect? _HintTitle(uint[] bottom, bool art)
    {
        var area = FireAndIce ? FIRE_HEADING : CRYSTAL_HEADING;
        if (art) area = area with { W = CRYSTAL_ART.X - area.X };
        var heading = new HintHeading(bottom, area);
        PixelTraversal.Apply(ref heading, FIRST_SAMPLE, area.W);
        if (heading.Right <= heading.Left) return null;

        var mirroredLeft = BOTTOM.W - heading.Right - COLUMN_WIDTH;
        var left = FireAndIce && mirroredLeft < heading.Right ? mirroredLeft : heading.Left;

        return new Rect(left - TITLE_PAD, area.Y, heading.Right - left + COLUMN_WIDTH + TITLE_PAD + TITLE_PAD, area.H);
    }

    private static Layer[] _Hint(uint[] bottom)
    {
        if (FireAndIce ? Count(bottom, BOTTOM.W, FIRE_FRAME, _Gold) == 0 :
            Count(bottom, BOTTOM.W, CRYSTAL_PAPER, static p => _Red(p) > BUBBLE_RED) < PAPER_SAMPLES)
            return STAGE_ONLY;

        var open = _scene == _detail;
        var art = _HasHeaderArt(bottom);
        if (_HintTitle(bottom, art) is not { } title) return HINT_FALLBACK;

        var extra = _HintSpace(bottom);
        var strip = HINT_STRIP with
        {
            Y = HINT_STRIP.Y - extra,
            H = HINT_STRIP.H + extra,
            W = HINT_STRIP.W + (art ? BADGE_SIZE + BADGE_GAP : EMPTY)
        };
        var banner = new Layer(true, title, strip, FireAndIce ? Style.FireHint : Style.CrystalHint);
        if (_brief.Length == 0 || _brief[BANNER_INDEX] != banner)
        {
            var expanded = banner with { Style = FireAndIce ? Style.FireOpen : Style.CrystalOpen };
            var box = HINT_DETAIL.Destination;
            var detail = HINT_DETAIL with { Destination = box with { Y = box.Y - extra } };
            var badge = _HintBadge(strip);
            _brief = art ? [WIDE, banner, badge] : [WIDE, banner];
            _detail = art ? [WIDE, expanded, badge, detail] : [WIDE, expanded, detail];
        }

        return open ? _detail : _brief;
    }

    private static Layer _HintBadge(Rect strip)
    {
        var y = strip.Y + (int)((strip.H + BAR_TOP - BADGE_SIZE) * HALF);
        return new(true, CRYSTAL_ART, new(strip.X + BADGE_X, y, BADGE_SIZE, BADGE_SIZE), Style.HintArt);
    }

    internal static bool ToggleHint(float x, float y)
    {
        var layers = Current;
        if (layers != _brief && layers != _detail) return false;

        var r = Destination(layers[BANNER_INDEX], layers);
        var localX = x - r.X + (y - r.Y - (BAR_TOP + r.H) * HALF) * BAR_SLOPE;
        if (localX < BAR_LEFT || localX >= r.W - BAR_INSET || y < r.Y + BAR_TOP || y >= r.Y + r.H) return false;

        _scene = layers == _brief ? _detail : _brief;
        return true;
    }
}
