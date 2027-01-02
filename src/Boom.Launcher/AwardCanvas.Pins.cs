using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal abstract unsafe partial class AwardCanvas
{
    protected readonly record struct Paint(uint Sky, uint Shadow);
    private const uint PIN_GREY = 0x8a9a9f, PIN_DARK = 0x25343b;
    private const uint PIN_SILVER = 0xcedeeb;
    private const int KEYLINE = 143, METAL = 133, RIM = 118, ENAMEL = 111, DROP = 5;
    protected const float THUMB = .277f, SHINE_CYCLE = 440f, GLEAM = 10f, FLARE = 3.5f;
    private const int STAR_X = 51, STAR_Y = 47, SHINE_X = 60, SHINE_Y = 37;
    private const int TAIL = 3;
    private static readonly int[] PAPER_INDICES = [0, 1, 6, 6, 1, 2, 6, 2, 4, 4, 2, 3, 4, 5, 6];
    private static readonly Paint SONIC_PAINT = new(0x167ffc, 0x123394);
    private static readonly Paint AMY_PAINT = new(0xfe518a, 0x9a1657);
    private static readonly Paint TAILS_PAINT = new(0xffad1c, 0xb74413);
    private static readonly Paint KNUCKLES_PAINT = new(0xff533a, 0xab1532);
    private static readonly Paint STICKS_PAINT = new(0x00bf9d, 0x086065);
    private static readonly Paint TEAM_PAINT = new(0x9c70ef, 0x452283);
    private static readonly (int Ax, int Ay, int Bx, int By)[] RAYS =
    [
        (4, 0, 42, 0), (67, 0, 82, 0), (133, 0, 172, 0), (205, 15, 205, 43),
        (205, 76, 205, 86), (205, 123, 205, 146), (156, 180, 190, 180), (110, 180, 126, 180),
        (36, 180, 78, 180), (0, 131, 0, 166), (0, 96, 0, 113), (0, 30, 0, 58)
    ];

    private static readonly Paint SC_SONIC_PAINT = new(0x297dfc, 0x292394);
    private static readonly Paint SC_AMY_PAINT = new(0xfc73c0, 0x962780);
    private static readonly Paint SC_TAILS_PAINT = new(0xffc52b, 0xa54410);
    private static readonly Paint SC_KNUCKLES_PAINT = new(0xf75457, 0x9e2244);
    private static readonly Paint SC_STICKS_PAINT = new(0x35e2bf, 0x075c64);
    private static readonly Paint SC_SHADOW_PAINT = new(0xb33c7a, 0x3c174e);
    private static readonly Paint SC_TEAM_PAINT = new(0x9280ff, 0x492ba8);

    private static readonly Paint FI_SONIC_PAINT = new(0x1494ff, 0x003b92);
    private static readonly Paint FI_AMY_PAINT = new(0xff6d90, 0xab2046);
    private static readonly Paint FI_TAILS_PAINT = new(FIRE_GOLD, 0x954109);
    private static readonly Paint FI_KNUCKLES_PAINT = new(0xf7452e, 0x9a142b);
    private static readonly Paint FI_STICKS_PAINT = new(0xff9842, 0x713716);
    private static readonly Paint FI_EGGMAN_PAINT = new(0xd5342b, 0x5f2035);
    private static readonly Paint FI_TEAM_PAINT = new(0x38e1ff, FROST_INK);

    private Paint _Palette(Paint lyric, Paint crystal, Paint fire)
    {
        if (_fireMenu) return fire;

        return _crystalMenu ? crystal : lyric;
    }

    protected Paint _Paint(string speaker)
    {
        const string sonic = "Sonic", amy = "Amy", tails = "Tails", knuckles = "Knuckles", sticks = "Sticks";
        const string fan = "Fan Challenge", shadow = "Shadow", eggman = "Eggman";
        return speaker switch
        {
            sonic => _Palette(SONIC_PAINT, SC_SONIC_PAINT, FI_SONIC_PAINT),
            amy => _Palette(AMY_PAINT, SC_AMY_PAINT, FI_AMY_PAINT),
            tails => _Palette(TAILS_PAINT, SC_TAILS_PAINT, FI_TAILS_PAINT),
            knuckles => _Palette(KNUCKLES_PAINT, SC_KNUCKLES_PAINT, FI_KNUCKLES_PAINT),
            sticks => _Palette(STICKS_PAINT, SC_STICKS_PAINT, FI_STICKS_PAINT),
            fan => _crystalMenu ? SC_SONIC_PAINT : KNUCKLES_PAINT,
            shadow when _crystalMenu => SC_SHADOW_PAINT,
            eggman when _fireMenu => FI_EGGMAN_PAINT,
            _ => _Palette(TEAM_PAINT, SC_TEAM_PAINT, FI_TEAM_PAINT)
        };
    }

    internal Titles.TitleScene.AwardPictures.Pins? Pictures { get; set; }

    protected void _Medallion(float x, float y, Achievement item, bool earned, float scale, bool preview)
    {
        void Disc(int diameter, uint light, uint shade, int drop = ORIGIN)
        {
            float width = diameter * scale, r = width * CENTER;
            _Plate(x - r, y - r + drop * scale, width, width, light, shade, radius: r);
        }

        Disc(KEYLINE, PIN_INK, PIN_INK, DROP);
        Disc(KEYLINE, preview ? WHITE : PIN_INK, PIN_INK);
        Disc(METAL, earned ? _awardHighlight : PIN_SILVER,
            earned ? _awardShadow : PIN_STEEL);
        Disc(RIM, PIN_INK, PIN_INK);
        Disc(ENAMEL, earned || preview ? DEEP : PIN_DARK, PIN_INK);
        bool muted = !preview && !earned;
        if (_Illustration(item, x, y, scale, earned, preview)) return;

        Array.ForEach(MARKS[item.Icon], mark => _DrawMark(mark, x, y, scale, muted));
    }

    private bool _Illustration(Achievement item, float x, float y, float scale, bool earned, bool preview)
    {
        const int side = 106, accent = 36, offsetX = 43, offsetY = 41;
        const int outer = 55, metal = 49, inner = 42;
        if (Pictures == null) return false;

        var key = item.Picture ?? item.Icon.ToString();
        if (!Pictures.Draw(_r, key, !preview && !earned, x, y, side * scale)) return false;

        if (!preview || item.Accent is not { } detail || !Pictures.Has(_r, detail)) return true;

        float cx = x + offsetX, cy = y + offsetY;
        void Disc(int size, uint light, uint shade)
        {
            float r = size * CENTER;
            _Plate(cx - r, cy - r, size, size, light, shade, radius: r);
        }

        Disc(outer, PIN_INK, PIN_INK);
        Disc(metal, earned ? _awardHighlight : PIN_SILVER, earned ? _awardShadow : PIN_STEEL);
        Disc(inner, DEEP, PIN_INK);
        Pictures.Draw(_r, detail, false, cx, cy, accent);
        return true;
    }

    private void _DrawMark(Mark mark, float x, float y, float scale, bool dim)
    {
        int[] path = mark.Points;
        float X(int i) => x + (path[i] - PIN_CENTER) * scale;
        float Y(int i) => y + (path[i + STEP] - PIN_CENTER) * scale;
        uint color = dim ? _MutedInk(mark.Color) : mark.Color;
        float width = mark.Width * scale;
        void Draw(int i)
        {
            if (i >= path.Length) return;

            if (mark.Width == POLYGON)
                _Triangle(color, X(ORIGIN), Y(ORIGIN), X(i - PAIR), Y(i - PAIR), X(i), Y(i));
            else
            {
                if (i > ORIGIN) _Stroke(X(i - PAIR), Y(i - PAIR), X(i), Y(i), width, color);
                float r = width * CENTER;
                _Plate(X(i) - r, Y(i) - r, width, width, color, color, radius: r);
            }

            Draw(i + PAIR);
        }

        Draw(mark.Width == POLYGON ? PAIR * PAIR : ORIGIN);
    }

    private static uint _MutedInk(uint color) => color switch
    {
        PIN_INK or DEEP => PIN_INK,
        BRONZE or BLUE or CHERRY or ORANGE or LEAF => PIN_STEEL,
        WHITE or FOAM or SUN => PIN_SILVER,
        _ => PIN_GREY
    };

    private void _Twinkle(float x, float y, float size)
    {
        Array.ForEach(CORNERS, side =>
        {
            _Triangle(WHITE, x - TAIL, y, x + TAIL, y, x, y + size * side);
            _Triangle(WHITE, x, y - TAIL, x, y + TAIL, x + size * side, y);
        });
    }

    private void _ElementBurst(int x, int y)
    {
        const int width = 205, height = 180, peak = 142, foot = 48;
        _Plate(x, y, width, height, FIRE_EDGE, CHERRY);
        _Triangle(BLUE, x + peak, y, x + width, y, x + width, y + height);
        _Triangle(SEA, x + peak, y, x + width, y + height, x + foot, y + height);
        _Stroke(x + peak, y, x + foot, y + height, TAIL, WHITE);
    }

    private void _Burst(int x, int y, Paint paint)
    {
        const int width = 205, artX = 94, artY = 89, motion = 9;
        const int size = 180, reach = 71, rayY = 52, rayBack = 21, rayLow = 152;
        const byte tint = 96, glint = 174;
        if (_fireMenu) _ElementBurst(x, y);
        else _Plate(x, y, width, size, paint.Sky, paint.Shadow);
        Array.ForEach(RAYS, ray => _Triangle(WHITE, x + artX, y + artY, x + ray.Ax, y + ray.Ay,
            x + ray.Bx, y + ray.By, tint));
        _Triangle(FOAM, x, y + rayY, x + reach, y + artY, x, y + rayY + motion, glint);
        _Triangle(FOAM, x + width, y + rayBack, x + artX, y + artY, x + width, y + rayBack + motion, glint);
        _Triangle(FOAM, x, y + rayLow, x + reach, y + artY, x, y + rayLow + motion, glint);
    }

    private void _CardPaper(int x, int y, int width, bool scenic)
    {
        const int left = 204, foot = 183, height = 180, count = 7;
        const int tail = 166, top = 74, tip = 103, low = 115, shoulder = 195, baseX = 191;
        const byte wash = 247, edge = 196;
        var near = _Tint(_paper, scenic ? wash : byte.MaxValue);
        var far = _Tint(_paper, scenic ? edge : byte.MaxValue);
        SDL_Vertex* vertices = stackalloc SDL_Vertex[count]
        {
            new() { position = new() { x = x + left, y = y }, color = near },
            new() { position = new() { x = x + width, y = y }, color = far },
            new() { position = new() { x = x + width, y = y + height }, color = far },
            new() { position = new() { x = x + foot, y = y + height }, color = near },
            new() { position = new() { x = x + baseX, y = y + low }, color = near },
            new() { position = new() { x = x + tail, y = y + tip }, color = near },
            new() { position = new() { x = x + shoulder, y = y + top }, color = near }
        };
        fixed (int* indices = PAPER_INDICES)
            SDL_RenderGeometry(_r, null, vertices, count, indices, PAPER_INDICES.Length);
    }

    protected void _Splash(int x, int y, int width, Paint paint, Achievement item, bool earned)
    {
        const int height = 180, artX = 94, artY = 89, panel = 205;
        var area = new SDL_FRect { x = x, y = y, w = width, h = height };
        bool scenic = Pictures?.DrawBackdrop(_r, item.Backdrop, area) == true;
        if (!scenic) _Burst(x, y, paint);
        else if (Theme == AwardTheme.Lyric)
        {
            area.w = panel;
            Pictures!.DrawBackdrop(_r, item.Backdrop, area);
        }

        _CardPaper(x, y, width, scenic);
        var cx = x + artX;
        var cy = y + artY;
        _Medallion(cx, cy, item, earned, NATURAL_SCALE, true);
        if (!earned) return;

        float flicker = MathF.Sin(SDL_GetTicks() / SHINE_CYCLE) * FLARE;
        _Twinkle(cx + STAR_X, cy - STAR_Y, GLEAM + flicker);
        _Twinkle(cx - SHINE_X, cy + SHINE_Y, GLEAM - flicker);
    }
}
