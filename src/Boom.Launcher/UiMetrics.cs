using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal enum Face { SemiBold, ExtraBold, BlackItalic }

internal readonly unsafe record struct UiMetrics(int Em, int Cell, int Columns, int Pad, int Baseline, string Letters, float[] Advance)
{
    private const int ORIGIN = 0, HALVES = 2;
    private const float CAP_RATIO = .6f, BASELINE_RATIO = .35f, EMPTY_WIDTH = 0f;
    private const char SPACE_GLYPH = ' ', MISSING_GLYPH = '?';

    private int _Glyph(char c, Face face)
    {
        int index = Letters.IndexOf(c);
        return (int)face * Letters.Length + (index >= ORIGIN ? index : Letters.IndexOf(MISSING_GLYPH));
    }

    internal float Width(string text, Face face) =>
        _Width(this, text, face);

    private static float _Width(UiMetrics font, string text, Face face) =>
        text.Aggregate(EMPTY_WIDTH, (w, c) => w + font.Advance[font._Glyph(c, face)]);

    internal void Draw(SDL_Renderer* renderer, SDL_Texture* texture, float center, float y, float size,
        string text, float limit, Face face, bool alignLeft)
    {
        var font = this;
        float width = Width(text, face);
        float scale = Math.Min(size / Em, limit / width);
        float x = center - (alignLeft ? ORIGIN : width * scale / HALVES) - Pad * scale;
        float baseline = y + size * CAP_RATIO + Em * scale * BASELINE_RATIO;
        int cell = Cell;

        Array.ForEach(text.ToCharArray(), c =>
        {
            int i = font._Glyph(c, face);
            if (c != SPACE_GLYPH)
            {
                var src = new SDL_FRect { x = i % font.Columns * cell, y = i / font.Columns * cell, w = cell, h = cell };
                var dest = new SDL_FRect { x = x, y = baseline - font.Baseline * scale, w = cell * scale, h = cell * scale };
                SDL_RenderTexture(renderer, texture, &src, &dest);
            }

            x += font.Advance[i] * scale;
        });
    }
}
