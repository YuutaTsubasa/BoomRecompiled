namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private const int NO_ROW = -1, CRYSTAL_HEADER = 11, FIRE_HEADER = 34, HEADER_HEIGHT = 22;
    private const int TITLE_X = 120, TITLE_WIDTH = 80, GUTTER = 35, TITLE_INK = 85, GUTTER_INK = 7;
    private const int PAUSE_RED = 195, PAUSE_GREEN_MIN = 92, PAUSE_GREEN_MAX = 215, PAUSE_BLUE = 85;
    private const int BUTTON_INK = 48, LABEL_INK = 15, HIGHLIGHT_INK = 105;
    private const int LEFT_EDGE = 55, RIGHT_EDGE = 223, EDGE_WIDTH = 42, EDGE_HEIGHT = 32, EDGE_RISE = 16;
    private const int LABEL_X = 136, LABEL_RISE = 9, LABEL_WIDTH = 48, LABEL_HEIGHT = 18;
    private const int FIRE_GLOW = 112, COOL_RED = 65, COOL_GREEN = 30;
    private const int CRYSTAL_GLOW = 185, CYAN_GREEN = 140, CYAN_RED = 45;
    private static readonly Rect SELECT_BADGE = new(0, 190, 46, 50), BACK_BADGE = new(274, 190, 46, 50);
    private static readonly int[] FIRE_ROWS = [85, 124, 164, 203], CRYSTAL_ROWS = [70, 110, 148, 187];

    internal static volatile int PauseRow = NO_ROW;
    internal static uint[]? FileFrame;

    private static bool _FileScreen(uint[] bottom, int header)
    {
        const int slotCount = 3, titleInk = 40;
        int Margin(int x) => Count(bottom, BOTTOM.W, new(x, header, GUTTER, HEADER_HEIGHT), _PauseGold);
        if (Margin(TITLE_X - GUTTER) < titleInk || Margin(TITLE_X + TITLE_WIDTH) < titleInk) return false;

        var rows = FireAndIce ? FIRE_ROWS : CRYSTAL_ROWS;
        return rows.Take(slotCount).All(y => Count(bottom, BOTTOM.W,
            new(LABEL_X, y - LABEL_RISE, LABEL_WIDTH, LABEL_HEIGHT), _White) >= LABEL_INK);
    }

    private static bool _PauseGold(uint p) => _Red(p) > PAUSE_RED &&
        _Green(p) is > PAUSE_GREEN_MIN and < PAUSE_GREEN_MAX && _BlueChannel(p) < PAUSE_BLUE;

    private static bool _PauseGlow(uint p) => FireAndIce
        ? _BlueChannel(p) > FIRE_GLOW && _BlueChannel(p) > _Red(p) + COOL_RED && _BlueChannel(p) > _Green(p) + COOL_GREEN
        : _BlueChannel(p) > CRYSTAL_GLOW && _Green(p) > CYAN_GREEN && _BlueChannel(p) > _Red(p) + CYAN_RED;

    private static int _SelectedRow(uint[] pixels, int header)
    {
        int Margin(int x) => Count(pixels, BOTTOM.W, new(x, header, GUTTER, HEADER_HEIGHT), _PauseGold);
        if (Margin(TITLE_X - GUTTER) > GUTTER_INK || Margin(TITLE_X + TITLE_WIDTH) > GUTTER_INK) return NO_ROW;

        int Glow(int x, int y) => Count(pixels, BOTTOM.W, new(x, y - EDGE_RISE, EDGE_WIDTH, EDGE_HEIGHT), _PauseGlow);
        var rows = FireAndIce ? FIRE_ROWS : CRYSTAL_ROWS;
        if (!Array.TrueForAll(rows, y => Count(pixels, BOTTOM.W,
            new(LABEL_X, y - LABEL_RISE, LABEL_WIDTH, LABEL_HEIGHT), _White) >= LABEL_INK)) return NO_ROW;

        return Array.FindIndex(rows, y => Glow(LEFT_EDGE, y) + Glow(RIGHT_EDGE, y) >= HIGHLIGHT_INK);
    }

    private static bool _ObservePause(uint[] bottom)
    {
        var header = FireAndIce ? FIRE_HEADER : CRYSTAL_HEADER;
        bool title = Count(bottom, BOTTOM.W, new(TITLE_X, header, TITLE_WIDTH, HEADER_HEIGHT), _PauseGold) >= TITLE_INK;
        var active = _scene == PAUSE;
        bool buttons = (title || active) && Count(bottom, BOTTOM.W, SELECT_BADGE, _White) >= BUTTON_INK &&
            Count(bottom, BOTTOM.W, BACK_BADGE, _White) >= BUTTON_INK;
        int row = title && buttons ? _SelectedRow(bottom, header) : NO_ROW;
        if (FileFrame == null && buttons && title && row == NO_ROW && !active && _FileScreen(bottom, header))
            FileFrame = (uint[])bottom.Clone();
        PauseRow = row;
        if (row == NO_ROW && !(active && buttons)) return false;

        _scene = PAUSE;
        return true;
    }
}
