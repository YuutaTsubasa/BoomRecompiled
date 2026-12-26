namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private struct HintHeading(uint[] pixels, Rect area) : IPixelVisitor
    {
        public int Left = area.X + area.W, Right = area.X;

        public void Visit(int index)
        {
            int x = area.X + index;
            if (Count(pixels, BOTTOM.W, new(x, area.Y, COLUMN_WIDTH, area.H), _Gold) == 0) return;

            Left = Math.Min(Left, x);
            Right = Math.Max(Right, x);
        }
    }

    private static readonly Rect FIRE_HEADING = new(56, 28, 208, 34), CRYSTAL_HEADING = new(102, 10, 204, 52);
    private static readonly Rect FIRE_FRAME = new(306, 76, 8, 52), CRYSTAL_PAPER = new(302, 134, 10, 20);
    private const int COLUMN_WIDTH = 1, TITLE_PAD = 2, BANNER_INDEX = 1, BAR_TOP = 64, BAR_LEFT = 132, BAR_RIGHT = 615;
    private const float BAR_SLOPE = .123f, BAR_CENTER = 116f;

    private static Layer[] _Hint(uint[] bottom)
    {
        if (FireAndIce ? Count(bottom, BOTTOM.W, FIRE_FRAME, _Gold) == 0 :
            Count(bottom, BOTTOM.W, CRYSTAL_PAPER, static p => _Red(p) > BUBBLE_RED) == 0)
            return STAGE_ONLY;

        bool open = _scene == _detail;
        var area = FireAndIce ? FIRE_HEADING : CRYSTAL_HEADING;
        var heading = new HintHeading(bottom, area);
        PixelTraversal.Apply(ref heading, FIRST_SAMPLE, area.W);
        if (heading.Right <= heading.Left) return HINT_FALLBACK;

        var title = new Rect(heading.Left - TITLE_PAD, area.Y, heading.Right - heading.Left + COLUMN_WIDTH + TITLE_PAD + TITLE_PAD, area.H);
        var banner = new Layer(true, title, HINT_STRIP, FireAndIce ? Style.FireHint : Style.CrystalHint);
        if (_brief.Length == 0 || _brief[BANNER_INDEX] != banner)
        {
            _brief = [WIDE, banner];
            _detail = [WIDE, banner with { Style = FireAndIce ? Style.FireOpen : Style.CrystalOpen }, HINT_DETAIL];
        }

        return open ? _detail : _brief;
    }

    internal static bool ToggleHint(float x, float y)
    {
        var layers = Current;
        if (layers != _brief && layers != _detail) return false;

        var r = FillStage ? Anchor(HINT_STRIP, ViewWidth) : HINT_STRIP;
        float localX = x - r.X + (y - r.Y - BAR_CENTER) * BAR_SLOPE;
        if (localX < BAR_LEFT || localX >= BAR_RIGHT || y < r.Y + BAR_TOP || y >= r.Y + r.H) return false;

        _scene = layers == _brief ? _detail : _brief;
        return true;
    }
}
