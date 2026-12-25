using static BitHelper;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private const int PAGE_LEFT = 300, PAGE_TOP = 179, PAGE_STEP = 80, PAGE_HEIGHT = 72;
    private const int PAGE_VALUE = 796, PAGE_DECREASE = 646, PAGE_INCREASE = 946;
    private const int PAGE_LABEL = 342, PAGE_BASE = 46, PAGE_FONT = 29, PAGE_NUMBER = 26;
    private const int BAR_LEFT = 260, BAR_Y = 27, BAR_HEIGHT = 50, BAR_BASE = 60;
    private const int ROUND = 10, GLOSS = 36, LIP = 7, OUTLINE = 3, PIXEL = 1;
    private const int TOP_ROW = 14, CAPTION_ROW = 170, SEAM = 227, STATS_END = 534;
    private const int HUD_EDGE = 88, CAPTION_EDGE = 42, STATS_EDGE = 215, FADE = 42, SLOPE = 10, BLUR = 36;
    private const uint ALPHA = 0xff000000, WHITE = 0xffffff, DARKEN = 0xfcfcfc;
    private const uint BAR_RIM = 0x3159ad, BAR_START = 0x414678, BAR_END = 0x090e35;
    private const uint RAIL = 0x115885, CAP = 0x0274a0, SHINE = 0x409ccb, SHADE = 0x01427c, LIGHT = 0x058fca;
    private const uint LIT_RIM = 0x13fcff, LIT_CAP = 0x91ffff, LIT_SHINE = 0x00a6cd, LIT_SHADE = 0x008bbd;
    private const string PAGE_LAYOUT = "Screen layout", PAGE_PAD = "Enlarge GamePad", PAGE_VOLUME = "Volume";
    private const string PAGE_DEAD = "Stick dead zone", PAGE_ON = "On", PAGE_OFF = "Off", PAGE_PERCENT = "{0}%";
    private const string PAGE_EXIT = "Exit game", PAGE_RETURN = "Return to launcher", PAGE_BACK = "B   Back";
    private const string PAGE_CONFIRM = "Leave without saving?    A   Confirm     B   Cancel";
    private const string PAGE_LESS = "<", PAGE_MORE = ">";
    private const int DISC_X = 1013, RADIUS = 17, DISC_FONT = 21, DISC_BASE = 8, SMOOTH = 8;
    private const uint DISC_BOTTOM = 0x999999, DISC_TEXT = 0x464646;
    private const string PAGE_SELECT = "A";
    private const int BACK_X = 104, BACK_Y = 640;

    private static uint _MixPage(uint a, uint b, int i, int length)
    {
        uint Blend(int start, int end) => (uint)(start + (end - start) * i / length);
        return ALPHA + ShiftLeft(Blend(_Red(a), _Red(b)), RED) + ShiftLeft(Blend(_Green(a), _Green(b)), GREEN)
            + Blend((byte)a, (byte)b);
    }

    private static uint _Sample(uint[] source, int x, int y)
    {
        uint r = ORIGIN, g = ORIGIN, b = ORIGIN;
        var radius = Math.Min(BLUR, Math.Min(x, W - x) - HUD_EDGE);
        var width = radius * HALVES + PIXEL;
        IndexRange.Apply(width, column =>
        {
            var color = source[y * W + x + column - radius];
            r += _Red(color);
            g += _Green(color);
            b += (byte)color;
        });
        return ALPHA + ShiftLeft(r / (uint)width, RED) + ShiftLeft(g / (uint)width, GREEN) + b / (uint)width;
    }

    private static void _ClearBand(uint[] source, int start, int end, int margin)
    {
        var dst = (uint*)_surface->pixels;
        IndexRange.Apply(W - HALVES * margin, column =>
        {
            int x = column + margin;
            int edge = Math.Min(x, W - x) - margin;
            var a = _Sample(source, x, start);
            var b = _Sample(source, x, end);
            IndexRange.Apply(end - start, line =>
            {
                int i = (start + line) * W + x;
                var color = _MixPage(a, b, line, end - start);
                int width = start == SEAM ? edge : FADE;
                int fade = Math.Min(width, Math.Min(line, end - start - line) * SMOOTH);
                dst[i] = fade < FADE ? _MixPage(source[i], color, fade, FADE) : color;
            });
        });
    }

    private static void _Backdrop(uint[] source, bool native)
    {
        var dst = (uint*)_surface->pixels;
        if (!native)
        {
            _Soften(source, W, H);
            IndexRange.Apply(W * H, i => dst[i] = ALPHA + ShiftRight(Mask(source[i], DARKEN), HALVES));
            return;
        }

        source.AsSpan().CopyTo(new Span<uint>(dst, W * H));
        _ClearBand(source, TOP_ROW, SEAM, HUD_EDGE);
        _ClearBand(source, SEAM, STATS_END, STATS_EDGE);
        IndexRange.Apply(SEAM - CAPTION_ROW, line =>
        {
            int y = CAPTION_ROW + line;
            void Restore(int x, int side)
            {
                var a = source[CAPTION_ROW * W + x + line * side / SLOPE];
                var b = source[SEAM * W + x + (y - SEAM) * side / SLOPE];
                dst[y * W + x] = _MixPage(a, b, line, SEAM - CAPTION_ROW);
            }

            IndexRange.Apply(HUD_EDGE - CAPTION_EDGE, column =>
            {
                Restore(CAPTION_EDGE + column, PIXEL);
                Restore(W - PIXEL - CAPTION_EDGE - column, -PIXEL);
            });
        });
    }

    private static void _PageButton(int y, bool selected, int left, int right)
    {
        var rim = selected ? LIT_RIM : RAIL;
        var cap = selected ? LIT_CAP : SHINE;
        var body = selected ? LIT_SHADE : SHADE;
        var gloss = selected ? LIT_SHINE : CAP;
        var light = selected ? LIT_RIM : LIGHT;
        var border = selected ? WHITE : CAP;
        IndexRange.Apply(PAGE_HEIGHT, line =>
        {
            var distance = line - GLOSS;
            var x = left + ROUND * distance * distance / (GLOSS * GLOSS);
            var width = right - x - (x - left);
            var depth = Math.Min(line, PAGE_HEIGHT - PIXEL - line);
            _Box(x, y + line, width, PIXEL, rim);
            if (depth < OUTLINE) return;

            _Box(x + OUTLINE, y + line, width - HALVES * OUTLINE, PIXEL, border);
            if (depth < LIP) return;

            var tint = line < GLOSS ? _MixPage(cap, gloss, line, GLOSS)
                : _MixPage(body, light, distance, GLOSS);
            _Box(x + LIP, y + line, width - HALVES * LIP, PIXEL, tint);
        });
    }

    private static void _PageSelect(int y)
    {
        IndexRange.Apply(RADIUS * HALVES, line =>
        {
            var offset = line - RADIUS;
            var w = (int)Math.Round(Math.Sqrt(RADIUS * RADIUS - offset * offset));
            var color = _MixPage(WHITE, DISC_BOTTOM, line, RADIUS * HALVES);
            _Box(DISC_X - w, y + offset, w * HALVES, PIXEL, color);
        });
        _Text(PAGE_SELECT, DISC_X, y + DISC_BASE, DISC_FONT, DISC_TEXT, BOLD, true);
    }

    private static void _PageRow(GameMenu menu, MenuRow row, string label, string? value = null)
    {
        var y = PAGE_TOP + ((int)row - (int)MenuRow.Layout) * PAGE_STEP;
        _PageButton(y, menu.Row == row, PAGE_LEFT, W - PAGE_LEFT);
        if (menu.Row == row) _PageSelect(y + GLOSS);
        int baseline = y + PAGE_BASE;
        void Write(string text, int x, int size, bool center = true)
        {
            _Text(text, x, baseline + HALVES, size, SHADE, BOLD, center);
            _Text(text, x, baseline, size, WHITE, BOLD, center);
        }

        if (value == null) { Write(label, CENTER, menu.Confirm ? PAGE_NUMBER : PAGE_FONT); return; }

        Write(label, PAGE_LABEL, PAGE_FONT, false);
        Write(PAGE_LESS, PAGE_DECREASE, PAGE_FONT);
        Write(value, PAGE_VALUE, PAGE_NUMBER);
        Write(PAGE_MORE, PAGE_INCREASE, PAGE_FONT);
    }

    private static void _Page(GameMenu menu, bool native)
    {
        IndexRange.Apply(BAR_HEIGHT, line =>
        {
            var x = BAR_LEFT + line / OUTLINE;
            _Box(x, BAR_Y + line, W - HALVES * x, PIXEL, BAR_RIM);
            if (line < OUTLINE || line >= BAR_HEIGHT - OUTLINE) return;

            var c = line < LIP * HALVES ? _MixPage(BAR_START, BAR_END, line, GLOSS) : BAR_END;
            _Box(x + OUTLINE, BAR_Y + line, W - HALVES * (x + OUTLINE), PIXEL, c);
        });
        _Text(TITLE, CENTER, BAR_BASE, PAGE_FONT, WHITE, BOLD, true);
        _PageRow(menu, MenuRow.Layout, PAGE_LAYOUT, menu.Mode.Label());
        _PageRow(menu, MenuRow.Enlarge, PAGE_PAD, menu.Expanded ? PAGE_ON : PAGE_OFF);
        _PageRow(menu, MenuRow.Volume, PAGE_VOLUME, string.Format(PAGE_PERCENT, menu.Volume));
        _PageRow(menu, MenuRow.DeadZone, PAGE_DEAD, string.Format(PAGE_PERCENT, menu.Zone));
        var leave = MenuStartup.Launched ? PAGE_RETURN : PAGE_EXIT;
        _PageRow(menu, MenuRow.Leave, menu.Confirm ? PAGE_CONFIRM : leave);
        if (native) return;

        _Text(PAGE_BACK, BACK_X, BACK_Y, PAGE_FONT, WHITE, BOLD, true);
    }
}
