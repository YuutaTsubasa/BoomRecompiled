using static BitHelper;

namespace Boom.Ctr;

internal static partial class PauseRows
{
    private const int LABEL_WIDTH = 208, LABEL_HEIGHT = 26, LABEL_LEFT = CENTER - LABEL_WIDTH / 2;
    private const int LABEL_OFFSET = (ROW_HEIGHT - LABEL_HEIGHT) / 2;
    private const int SOURCE_INSET = (SOURCE_HEIGHT - ROW_HEIGHT) / 2;
    private const int BAND_EDGE = 86, TEXT_LIMIT = 74, FEATHER = 18;
    private const int SC_MARGIN = 26, FI_MARGIN = 51;
    private const int RED_SHIFT = 16, CHANNEL = 255, LOW = 84, WHITE = 140, GLYPH = 15, NEUTRAL = 24, GREEN_SHIFT = 8;
    private const uint CLEAR = 0xff010101;
    private static readonly uint[] COMPOSITE = new uint[WIDTH * HEIGHT];
    private static volatile uint[]? _caption;

    internal static void Prepare()
    {
        _caption ??= MenuPanel.Caption(LABEL_WIDTH, LABEL_HEIGHT, ScreenComposition.FireAndIce);
    }

    internal static uint[] Compose(uint[] source, int active, bool fire, bool focused)
    {
        var caption = _caption;
        if (active < FIRST || caption == null) return source;

        var top = _Top(fire);
        var margin = fire ? FI_MARGIN : SC_MARGIN;
        source.CopyTo(COMPOSITE, FIRST);
        var blank = active == FIRST ? SECOND : FIRST;
        IndexRange.Apply(ROWS * ROW_HEIGHT, line =>
        {
            int row = line / ROW_HEIGHT, offset = line % ROW_HEIGHT;
            var guest = row > SETTINGS ? row - SECOND : row;
            var dst = (top + line) * WIDTH;
            int Source(int index) => (top + index * SOURCE_HEIGHT + SOURCE_INSET + offset) * WIDTH;
            if (row == SETTINGS)
            {
                _Band(source, Source(focused ? active : blank), dst, margin);
                _Caption(dst, offset, caption);
            }
            else if (focused && guest == active)
            {
                _Band(source, Source(blank), dst, margin);
                _RestoreText(source, Source(active), dst, fire);
            }
            else _CopyRow(source, Source(guest), dst, margin);
        });
        return COMPOSITE;
    }

    private static void _CopyRow(uint[] source, int src, int dst, int margin)
    {
        var start = margin + FEATHER;
        Array.Copy(source, src + start, COMPOSITE, dst + start, WIDTH - start * HALVES);
        IndexRange.Apply(FEATHER, i =>
        {
            void Blend(int x)
            {
                var p = source[src + x];
                var q = source[dst + x];
                uint Channel(int shift) => (Extract(p, shift, CHANNEL) * (uint)i +
                    Extract(q, shift, CHANNEL) * (uint)(FEATHER - i)) / FEATHER;
                const uint opaque = 0xff000000;
                COMPOSITE[dst + x] = opaque + ShiftLeft(Channel(RED_SHIFT), RED_SHIFT) +
                    ShiftLeft(Channel(GREEN_SHIFT), GREEN_SHIFT) + Channel(FIRST);
            }

            Blend(margin + i);
            Blend(WIDTH - SECOND - margin - i);
        });
    }

    private static void _Band(uint[] source, int src, int dst, int margin)
    {
        _CopyRow(source, src, dst, margin);
        IndexRange.Apply(CENTER - BAND_EDGE, i =>
        {
            var sample = BAND_EDGE - i / HALVES;
            COMPOSITE[dst + BAND_EDGE + i] = source[src + sample];
            COMPOSITE[dst + WIDTH - BAND_EDGE - i] = source[src + WIDTH - sample];
        });
        COMPOSITE[dst + CENTER] = COMPOSITE[dst + CENTER - SECOND];
    }

    private static void _Caption(int dst, int offset, uint[] caption)
    {
        var line = offset - LABEL_OFFSET;
        if (line < FIRST || line >= LABEL_HEIGHT) return;

        IndexRange.Apply(LABEL_WIDTH, i =>
        {
            var ink = caption[line * LABEL_WIDTH + i];
            if (ink != CLEAR) COMPOSITE[dst + LABEL_LEFT + i] = ink;
        });
    }

    private static bool _Outline(uint[] source, int pixel, int step)
    {
        if (Mask(source[pixel], CHANNEL) < LOW) return true;

        return step != FIRST && _Outline(source, pixel + Math.Sign(step), step - Math.Sign(step));
    }

    private static void _RestoreText(uint[] source, int src, int dst, bool fire)
    {
        IndexRange.Apply(TEXT_LIMIT * HALVES, i =>
        {
            var x = CENTER - TEXT_LIMIT + i;
            var color = source[src + x];
            var red = Extract(color, RED_SHIFT, CHANNEL);
            var blue = Mask(color, CHANNEL);
            bool ink = fire ? red > WHITE : blue < LOW || blue < red + NEUTRAL &&
                _Outline(source, src + x, GLYPH) && _Outline(source, src + x, -GLYPH);
            if (ink) COMPOSITE[dst + x] = color;
        });
    }
}
