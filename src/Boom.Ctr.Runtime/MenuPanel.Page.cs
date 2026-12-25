using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private const int PAGE_WIDTH = 320, PAGE_HEIGHT = 240, MID = PAGE_WIDTH / HALVES;
    private const int ROW_COUNT = 5, PITCH = 31, PAUSE_PITCH = 39, CRYSTAL_Y = 50, FIRE_Y = 65;
    private const int FIRE_TITLE = 45, CRYSTAL_TITLE = 22, TITLE_HALF = 40, TITLE_RISE = 13;
    private const int CRYSTAL_EDGE = 26, FIRE_EDGE = 51, FADE = 18, LONG_ROW = 2;
    private const int BAND = 80, NARROW_BAND = 49, STRETCH = 3, NARROW_STRETCH = 20;
    private const int LABEL = 64, PREVIOUS = 153, DISPLAY = 202, NEXT = 251;
    private const int BODY = 15, VALUE = 13, HEAD = 19, FIRE_HEAD = 17, RISE = 5, HEAD_RISE = 6, EDGE = 1;
    private const int TRIM = (PAUSE_PITCH - PITCH) / HALVES, BADGE_Y = 174, BADGE_X = 54;
    private const int FIRST_ROW = 0, OTHER_ROW = 1, SHADING = 2;
    private const uint BLACK = 0x000000, SNOW = 0xffffff, ORANGE = 0xffad00, ALPHA = 0xff000000;
    private const uint DARKEN = 0x3f3f3f, LILAC = 0x9bbaff, ICE = 0x66ffff;
    private const string SCREEN = "Layout", ZOOM = "Zoom", SOUND = "Volume", STICK = "Dead zone";
    private const string ENABLED = "On", DISABLED = "Off", LESS = "<", MORE = ">", UNIT = "%";
    private const string LAUNCHER = "Return to launcher", QUIT = "Exit game", QUESTION = "Exit without saving?";
    private const string SINGLE = "Single", INSET = "Inset", SIDE = "Side by side", WINDOWS = "Windows", DUAL = "Dual";
    private const string BUTTONS = "A   Select                 B   Back";
    private const int BUTTON_BASE = 234;

    private static string _Mode(ScreenMode mode) => mode switch
    {
        ScreenMode.Inset => INSET,
        ScreenMode.SideBySide => SIDE,
        ScreenMode.Windows => WINDOWS,
        ScreenMode.DualFullscreen => DUAL,
        _ => SINGLE
    };

    private static void _PageText(string text, int x, int y, uint color, bool fire, bool centered = true, int size = BODY)
    {
        var face = fire && size <= BODY ? SEMIBOLD : BOLD;
        void Outline(int dx, int dy) => _Text(text, x + dx, y + dy, size, BLACK, face, centered);
        Outline(-EDGE, ORIGIN);
        Outline(EDGE, ORIGIN);
        Outline(ORIGIN, -EDGE);
        Outline(ORIGIN, EDGE);
        _Text(text, x, y, size, color, face, centered);
    }

    private static void _PageLabels(GameMenu menu, bool fire, bool native)
    {
        _PageText(TITLE, MID, (fire ? FIRE_TITLE : CRYSTAL_TITLE) + HEAD_RISE, ORANGE, fire, true, fire ? FIRE_HEAD : HEAD);
        int Y(MenuRow row) => (fire ? FIRE_Y : CRYSTAL_Y) + ((int)row - (int)MenuRow.Layout) * PITCH + PITCH / HALVES + RISE;
        void Setting(MenuRow row, string label, string value)
        {
            int y = Y(row);
            uint arrow = menu.Row == row ? ORANGE : SNOW;
            _PageText(label, LABEL, y, SNOW, fire, false);
            _PageText(LESS, PREVIOUS, y, arrow, fire);
            _PageText(value, DISPLAY, y, SNOW, fire, true, value == SIDE ? VALUE : BODY);
            _PageText(MORE, NEXT, y, arrow, fire);
        }

        Setting(MenuRow.Layout, SCREEN, _Mode(menu.Mode));
        Setting(MenuRow.Enlarge, ZOOM, menu.Expanded ? ENABLED : DISABLED);
        Setting(MenuRow.Volume, SOUND, menu.Volume + UNIT);
        Setting(MenuRow.DeadZone, STICK, menu.Zone + UNIT);
        var exit = MenuStartup.Launched ? LAUNCHER : QUIT;
        _PageText(menu.Confirm ? QUESTION : exit, MID, Y(MenuRow.Leave), menu.Confirm ? ORANGE : SNOW, fire);
        if (native) return;

        _PageText(BUTTONS, MID, BUTTON_BASE, SNOW, fire);
    }

    internal static uint[] FileBackground(uint[] source, bool fire)
    {
        const int halfTitle = 74, crystalEdge = 54, firstSlot = 36, slotEnd = 97;
        const int binTop = 181, binLeft = 67, binRight = 116, bar = 48;
        var page = (uint[])source.Clone();
        int header = fire ? FIRE_TITLE : CRYSTAL_TITLE;
        IndexRange.Apply(TITLE_RISE * HALVES, line =>
        {
            var start = (header - TITLE_RISE - EDGE) * PAGE_WIDTH + MID - halfTitle;
            var end = start + (TITLE_RISE * HALVES + EDGE) * PAGE_WIDTH;
            IndexRange.Apply(halfTitle * HALVES, x =>
            {
                int fade = (line + EDGE) * FADE / (TITLE_RISE * HALVES + EDGE);
                page[start + (line + EDGE) * PAGE_WIDTH + x] = _Feather(source[end + x], source[start + x], fade);
            });
        });
        if (fire)
        {
            IndexRange.Apply(PAGE_HEIGHT - binTop, line =>
            {
                var start = (binTop + line) * PAGE_WIDTH;
                IndexRange.Apply(binRight - binLeft, i => page[start + binLeft + i] = source[start + PAGE_WIDTH - EDGE - binLeft - i]);
            });
            return page;
        }

        IndexRange.Apply(slotEnd - firstSlot, line =>
        {
            int y = (firstSlot + line) * PAGE_WIDTH;
            IndexRange.Apply(crystalEdge, x => page[y + x] = source[y + PAGE_WIDTH - EDGE - x]);
            if (firstSlot + line < CRYSTAL_Y) return;

            IndexRange.Apply(BAND - bar + EDGE, i =>
            {
                var sample = source[y + PAGE_WIDTH - EDGE - bar + i / NARROW_STRETCH];
                page[y + bar + i] = page[y + PAGE_WIDTH - EDGE - bar - i] = sample;
            });
        });
        return page;
    }

    private static void _ClearHeading(uint[] page, uint[] source, int header)
    {
        IndexRange.Apply(TITLE_RISE * HALVES, line =>
        {
            int dst = (header - TITLE_RISE + line) * PAGE_WIDTH;
            IndexRange.Apply(TITLE_HALF, i =>
            {
                page[dst + MID - TITLE_HALF + i] = source[dst + MID - TITLE_HALF - EDGE - i];
                page[dst + MID + TITLE_HALF - EDGE - i] = source[dst + MID + TITLE_HALF + i];
            });
        });
    }

    private static void _NativePage(uint[] page, uint[] source, int active, int selected, bool fire)
    {
        _ClearHeading(page, source, fire ? FIRE_TITLE : CRYSTAL_TITLE);
        var top = fire ? FIRE_Y : CRYSTAL_Y;
        var margin = fire ? FIRE_EDGE : CRYSTAL_EDGE;
        int blank = active == FIRST_ROW ? OTHER_ROW : FIRST_ROW;
        IndexRange.Apply(ROW_COUNT * PITCH, line =>
        {
            int row = line / PITCH == selected ? active : blank;
            int edge = top + line >= BADGE_Y ? BADGE_X : margin;
            int offset = line % PITCH;
            if (row == blank && line / PITCH % HALVES == OTHER_ROW) offset = PITCH - EDGE - offset;
            int src = (top + row * PAUSE_PITCH + TRIM + offset) * PAGE_WIDTH;
            int dst = (top + line) * PAGE_WIDTH;
            _PageLine(page, source, src, dst, edge, !fire && row == LONG_ROW);
        });
    }

    private static void _PageLine(uint[] page, uint[] source, int src, int dst, int edge, bool wide)
    {
        int band = wide ? NARROW_BAND : BAND, stretch = wide ? NARROW_STRETCH : STRETCH;
        IndexRange.Apply(MID - edge, i =>
        {
            int x = edge + i, sample = x <= band ? x : band - (x - band) / stretch;
            page[dst + x] = _Feather(source[src + sample], source[dst + x], i);
            page[dst + PAGE_WIDTH - EDGE - x] = _Feather(source[src + PAGE_WIDTH - EDGE - sample],
                source[dst + PAGE_WIDTH - EDGE - x], i);
        });
    }

    private static uint _Feather(uint p, uint q, int i)
    {
        if (i >= FADE) return p;

        uint Tone(int shift) => (BitHelper.Extract(p, shift, BYTE_MASK) * (uint)i +
            BitHelper.Extract(q, shift, BYTE_MASK) * (uint)(FADE - i)) / FADE;
        return ALPHA + BitHelper.ShiftLeft(Tone(RED), RED) + BitHelper.ShiftLeft(Tone(GREEN), GREEN) + Tone(ORIGIN);
    }

    private static void _DirectPage(uint[] page, int selected, bool fire)
    {
        _Soften(page, PAGE_WIDTH, PAGE_HEIGHT);
        int center = (fire ? FIRE_Y : CRYSTAL_Y) + selected * PITCH + PITCH / HALVES;
        IndexRange.Apply(page.Length, i =>
        {
            uint dark = ALPHA + BitHelper.Mask(BitHelper.ShiftRight(page[i], SHADING), DARKEN);
            int distance = Math.Abs(i / PAGE_WIDTH - center);
            page[i] = _Feather(dark, fire ? LILAC : ICE, distance);
        });
    }

    internal static uint[] Page(GameMenu menu, uint[] source, int active, bool fire)
    {
        var page = (uint[])source.Clone();
        int selected = (int)menu.Row - (int)MenuRow.Layout;
        if (active >= FIRST_ROW) _NativePage(page, source, active, selected, fire);
        else _DirectPage(page, selected, fire);
        lock (GATE)
        {
            if (_surface == null) _Init();
            Span<uint> Line(int y) => new((uint*)_surface->pixels + y * W, PAGE_WIDTH);
            IndexRange.Apply(PAGE_HEIGHT, y => page.AsSpan(y * PAGE_WIDTH, PAGE_WIDTH).CopyTo(Line(y)));
            _PageLabels(menu, fire, active >= FIRST_ROW);
            SDL_RenderPresent(_renderer);
            IndexRange.Apply(PAGE_HEIGHT, y => Line(y).CopyTo(page.AsSpan(y * PAGE_WIDTH)));
        }

        return page;
    }
}
