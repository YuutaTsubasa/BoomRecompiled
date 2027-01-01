using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal enum AwardTheme { Lyric, Crystal, Fire }

internal abstract unsafe partial class AwardCanvas(SDL_Renderer* renderer)
{
    protected readonly SDL_Renderer* _r = renderer;
    protected abstract AwardTheme Theme { get; }
    protected bool _fireMenu => Theme == AwardTheme.Fire;
    private bool _crystalMenu => Theme == AwardTheme.Crystal;
    protected const int ORIGIN = 0, STEP = 1, HALVES = 2, OPAQUE = 255;
    protected const int NATURAL_SCALE = 1, TRIANGLE_SIZE = 3, MIDDLE_VERTEX = 1, LAST_VERTEX = 2;
    protected const float CENTER = .5f;
    protected const uint WHITE = 0xfffaf0, PIN_INK = 0x0c2036, PIN_STEEL = 0x708396;
    protected const uint CRYSTAL_SHADE = 0x339e9au, CRYSTAL_LIGHT = 0xd4fff0, CRYSTAL_COLOR = 0x75e0ce;
    protected const uint SHEET = 0xfff9e6, CRYSTAL_PAPER = 0xf0faff;
    protected const uint QUOTE_INK = 0x102034, CRYSTAL_INK = 0x172657;
    internal const string AWARD_ID = "#{0:00}", AWARD_EARNED = "UNLOCKED";
    private const float CHANNEL_MAX = 255f;
    private const int NO_INDICES = 0, SQUARE_STEPS = 0, MIN_SEGMENTS = 1, CUT_LIMIT = 15;
    private const float SLICE = .36f, UPPER_REACH = .66f, UPPER_START = .09f, TOP_RISE = .04f;
    private const float TIP_REACH = .72f, TIP_RISE = .02f, TIP_DROP = .53f;
    private const int CUT_GAP = 2;
    private const float LOWER_REACH = .25f, LOWER_RISE = .38f, LOWER_DROP = .42f, LEFT_REACH = .90f;
    private const float LEFT_RISE = .74f, LEFT_DROP = .31f, BOTTOM_REACH = .44f, BOTTOM_DROP = 1.045f;
    private const float HALF_WIDTH = .5f;
    private const int LAST_CORNER = 3, LOWER_HALF = 2, FAN_ANCHOR = 0;
    private const int CORNER_STEPS = 6, CORNER_COUNT = 4;
    private static readonly int[] SQUARE_VERTICES = Enumerable.Range(0, CORNER_COUNT).ToArray();
    private static readonly int[] ROUNDED_VERTICES = Enumerable.Range(0, CORNER_COUNT * (CORNER_STEPS + 1)).ToArray();
    protected static readonly int[] CORNERS = [-1, 1];

    protected const uint FIRE_GOLD = 0xffd133, FIRE_GLOW = 0xfff8df, FIRE_COPPER = 0xbe5b19, FIRE_EDGE = 0xff791b;
    protected const uint FROST = 0x7bf0f0, FROST_INK = 0x001e5a, FROST_TEXT = 0xc6e8fa, FROST_PAPER = 0xecfbff;

    protected uint _AwardColor(uint lyric, uint crystal, uint fire)
    {
        if (_fireMenu) return fire;

        return _crystalMenu ? crystal : lyric;
    }

    protected uint _awardHighlight => _AwardColor(SUN, CRYSTAL_LIGHT, FIRE_GLOW);
    protected uint _awardShadow => _AwardColor(BRONZE, CRYSTAL_SHADE, FIRE_COPPER);
    protected uint _awardStripe => _AwardColor(GOLD, CRYSTAL_COLOR, FIRE_EDGE);
    protected uint _paper => _AwardColor(SHEET, CRYSTAL_PAPER, FROST_PAPER);
    protected uint _titleInk => _AwardColor(QUOTE_INK, CRYSTAL_INK, FROST_INK);

    protected void _Box(float x, float y, float w, float h, uint rgb, byte alpha = OPAQUE)
    {
        var rect = new SDL_FRect { x = x, y = y, w = w, h = h };
        SDL_SetRenderDrawColor(_r, BitHelper.Red(rgb), BitHelper.Green(rgb), (byte)rgb, alpha);
        SDL_RenderFillRect(_r, &rect);
    }

    protected static SDL_FColor _Tint(uint c, byte opacity = OPAQUE) => new()
    {
        r = BitHelper.Red(c) / CHANNEL_MAX, g = BitHelper.Green(c) / CHANNEL_MAX, b = (byte)c / CHANNEL_MAX, a = opacity / CHANNEL_MAX
    };

    protected void _Triangle(uint color, float x1, float y1, float x2, float y2, float x3, float y3, byte opacity = OPAQUE)
    {
        var c = _Tint(color, opacity);
        SDL_Vertex* v = stackalloc SDL_Vertex[TRIANGLE_SIZE];
        v[0] = new() { position = new() { x = x1, y = y1 }, color = c };
        v[MIDDLE_VERTEX] = new() { position = new() { x = x2, y = y2 }, color = c };
        v[LAST_VERTEX] = new() { position = new() { x = x3, y = y3 }, color = c };
        SDL_RenderGeometry(_r, null, v, TRIANGLE_SIZE, null, NO_INDICES);
    }

    protected void _Plate(float x, float y, float w, float h, uint upper, uint lower,
        float lean = 0, float radius = 0, byte opacity = OPAQUE, byte? bottomAlpha = null)
    {
        int steps = radius == 0 ? SQUARE_STEPS : CORNER_STEPS;
        radius = Math.Min(radius, Math.Min(w, h) / HALVES);
        int count = (steps + 1) * CORNER_COUNT;
        SDL_Vertex* v = stackalloc SDL_Vertex[count];
        int* indices = stackalloc int[(count - LAST_VERTEX) * TRIANGLE_SIZE];
        var a = _Tint(upper, opacity);
        var b = _Tint(lower, bottomAlpha ?? opacity);
        Array.ForEach(steps == 0 ? SQUARE_VERTICES : ROUNDED_VERTICES, j =>
        {
            int quadrant = j / (steps + 1);
            var angle = (quadrant + LOWER_HALF + (j % (steps + 1)) / (float)Math.Max(steps, MIN_SEGMENTS)) * MathF.PI / HALVES;
            var (sin, cos) = MathF.SinCos(angle);
            float px = (quadrant is 0 or LAST_CORNER ? radius : w - radius) + cos * radius;
            float py = (quadrant < LOWER_HALF ? radius : h - radius) + sin * radius;
            float t = py / h;
            v[j] = new()
            {
                position = new() { x = x + px + lean * t, y = y + py },
                color = new() { r = float.Lerp(a.r, b.r, t), g = float.Lerp(a.g, b.g, t),
                    b = float.Lerp(a.b, b.b, t), a = float.Lerp(a.a, b.a, t) }
            };
            if (j < LAST_VERTEX) return;

            var offset = (j - LAST_VERTEX) * TRIANGLE_SIZE;
            indices[offset] = FAN_ANCHOR;
            indices[offset + 1] = j - 1;
            indices[offset + LAST_VERTEX] = j;
        });
        SDL_RenderGeometry(_r, null, v, count, indices, (count - LAST_VERTEX) * TRIANGLE_SIZE);
    }

    protected void _Brush(float x, float y, float width, float height, uint color)
    {
        float end = x + width;
        float cut = Math.Min(CUT_LIMIT, height * SLICE);
        _Plate(x, y, width, height, color, color, -cut);
        _Triangle(color, x, y, x + width*UPPER_REACH, y, x + width*UPPER_START, y-height*TOP_RISE);
        _Triangle(color, end-1, y, end+cut*TIP_REACH, y-height*TIP_RISE, end-cut, y+height*TIP_DROP);
        _Triangle(color, end-cut-CUT_GAP, y+height, end+cut*LOWER_REACH, y+height*LOWER_RISE, end-cut, y+height*LOWER_DROP);
        _Triangle(color, x+1, y, x-cut*LEFT_REACH, y+height*LEFT_RISE, x+cut, y+height*LEFT_DROP);
        _Triangle(color, x-cut, y+height, x+width*BOTTOM_REACH, y+height, x+cut, y+height*BOTTOM_DROP);
    }

    protected void _Stroke(float x, float y, float xx, float yy, float thickness, uint color)
    {
        float dx = xx - x, dy = yy - y;
        float f = thickness * HALF_WIDTH / MathF.Sqrt(dx * dx + dy * dy);
        float u = dy * f, v = -dx * f;
        x += v; xx -= v; y -= u; yy += u;
        _Triangle(color, x + u, y + v, xx + u, yy + v, x - u, y - v);
        _Triangle(color, x - u, y - v, xx + u, yy + v, xx - u, yy - v);
    }
}
