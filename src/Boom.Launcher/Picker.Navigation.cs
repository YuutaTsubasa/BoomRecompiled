using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal enum Page { Games, Settings, Extras, Title }
internal enum MenuAction { None, Play, Bind, Layout, Scale, Renderer, Quit }

internal sealed unsafe partial class Picker
{
    public Page Page { get; private set; }
    private int _row;
    private bool _TitleReady(int selected) => _widths[selected] >= WIDTH - TITLE_TOLERANCE;
    private const int ROW_TOP = 294, ROW_STEP = 78, ROW_HEIGHT = 63;
    private const int SIDE_TOP = 212, SIDE_STEP = 88;
    private const int PREVIEW_X = 810, PREVIEW_Y = 183;
    private const int TAB_LEFT = 393, TAB_WIDTH = 184;

    public void Open(Page page)
    {
        Page = page;
        _row = FIRST_ROW;
    }

    private static readonly MenuAction[] TV_OPTIONS = OperatingSystem.IsLinux()
        ? [MenuAction.Layout, MenuAction.Renderer, MenuAction.Bind]
        : [MenuAction.Layout, MenuAction.Bind];
    private static readonly MenuAction[] HANDHELD_OPTIONS = OperatingSystem.IsLinux()
        ? [MenuAction.Layout, MenuAction.Scale, MenuAction.Renderer, MenuAction.Bind]
        : [MenuAction.Layout, MenuAction.Scale, MenuAction.Bind];

    private static MenuAction[] _Rows(int selected) => Game.All[selected].WiiU ? TV_OPTIONS : HANDHELD_OPTIONS;
    private static int _RowCount(int selected) => _Rows(selected).Length;
    private static int _Wrap(int value, int delta, int count) => (value + delta + count) % count;

    public MenuAction Navigate(SDL_Scancode key, ref int selected, out int delta)
    {
        delta = key is SDL_SCANCODE_LEFT or SDL_SCANCODE_A or SDL_SCANCODE_UP or SDL_SCANCODE_W or SDL_SCANCODE_Q ? -STEP : STEP;
        var confirm = key is SDL_SCANCODE_SPACE or SDL_SCANCODE_RETURN or SDL_SCANCODE_Z;
        var vertical = key is SDL_SCANCODE_UP or SDL_SCANCODE_W or SDL_SCANCODE_DOWN or SDL_SCANCODE_S;
        var horizontal = key is SDL_SCANCODE_LEFT or SDL_SCANCODE_A or SDL_SCANCODE_RIGHT or SDL_SCANCODE_D;
        if (key == SDL_SCANCODE_ESCAPE)
            return _Back();

        if (Page == Page.Title)
            return confirm && _TitleReady(selected) ? MenuAction.Play : MenuAction.None;

        return _NavigateMenu(key, ref selected, delta, vertical, horizontal, confirm);
    }

    private MenuAction _NavigateMenu(SDL_Scancode key, ref int selected, int delta, bool vertical, bool horizontal, bool confirm)
    {
        if (key == SDL_SCANCODE_TAB) Open(Page == Page.Settings ? Page.Games : Page.Settings);
        else if (key is SDL_SCANCODE_Q or SDL_SCANCODE_E) Open((Page)_Wrap((int)Page, delta, TAB_COUNT));
        else if (key == SDL_SCANCODE_C || Page != Page.Settings && (vertical || horizontal))
        {
            selected = _Wrap(selected, delta, Game.All.Length);
            _row = FIRST_ROW;
        }
        else if (Page == Page.Games && confirm) return MenuAction.Play;
        else if (Page == Page.Settings) return _Adjust(selected, delta, vertical, horizontal, confirm);

        return MenuAction.None;
    }

    private MenuAction _Back()
    {
        if (Page == Page.Games) return MenuAction.Quit;

        Open(Page.Games);
        return MenuAction.None;
    }

    private MenuAction _Adjust(int selected, int delta, bool vertical, bool horizontal, bool confirm)
    {
        if (vertical) _row = _Wrap(_row, delta, _RowCount(selected));
        if (!confirm && !horizontal) return MenuAction.None;

        var action = _Rows(selected)[_row];
        return action == MenuAction.Bind && !confirm ? MenuAction.None : action;
    }

    private static int _RowAt(float x, float y, int selected)
    {
        var row = (int)((y - ROW_TOP) / ROW_STEP);
        float left = _RowLeft(row, y);
        return y >= ROW_TOP && row < _RowCount(selected) && y < ROW_TOP + row * ROW_STEP + ROW_HEIGHT
            && x >= left && x < left + ROW_WIDTH ? row : MISSING_ROW;
    }

    private static float _RowLeft(int row, float y) => ROW_ORIGIN - row * ROW_INDENT - (y - ROW_TOP - row * ROW_STEP) * ROW_SLOPE;

    public void Hover(float x, float y, int selected)
    {
        if (Page != Page.Settings) return;

        int row = _RowAt(x, y, selected);
        if (row < 0) return;

        _row = row;
    }

    public SDL_Scancode Click(float x, float y, ScreenMode mode, ref int selected)
    {
        if (x is < 0 or >= WIDTH || y is < 0 or >= HEIGHT) return SDL_SCANCODE_UNKNOWN;

        if (Page == Page.Title)
            return y >= FOOTER && x < BACK_EDGE ? SDL_SCANCODE_ESCAPE : SDL_SCANCODE_RETURN;

        if (Page != Page.Games && y is >= TAB_TOP and < TAB_BOTTOM) return _ClickTab(x, y);

        if (y >= FOOTER) return _ClickFooter(x, selected);

        if (Page != Page.Games) return _ClickSidebar(x, y, mode, ref selected);

        selected = _TileIndex(x);
        return SDL_SCANCODE_RETURN;
    }

    private int _TileIndex(float x)
    {
        if (x < _widths[0]) return LYRIC_INDEX;

        return x < _widths[0] + _widths[CRYSTAL_INDEX] ? CRYSTAL_INDEX : ICE_INDEX;
    }

    private SDL_Scancode _ClickTab(float x, float y)
    {
        float u = x + (y - TAB_MIDLINE) * TAB_SLOPE - TAB_LEFT;
        if (u is >= -TAB_WING and < 0) return SDL_SCANCODE_Q;

        if (u is >= 0 and < TAB_WIDTH * TAB_COUNT) Open((Page)(int)(u / TAB_WIDTH));
        if (u >= TAB_WIDTH * TAB_COUNT && u < TAB_WIDTH * TAB_COUNT + TAB_WING) return SDL_SCANCODE_E;

        return SDL_SCANCODE_UNKNOWN;
    }

    private SDL_Scancode _ClickFooter(float x, int selected)
    {
        if (x >= BACK_LEFT) return SDL_SCANCODE_ESCAPE;

        if (x is >= NAV_LEFT and < NAV_RIGHT) return SDL_SCANCODE_DOWN;

        if (Page == Page.Settings && x is >= SETTING_LEFT and < SETTING_RIGHT && _row != _RowCount(selected) - 1)
            return x < SETTING_SPLIT ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;

        return _ClickAction(x);
    }

    private SDL_Scancode _ClickAction(float x)
    {
        if (Page == Page.Games && x is >= TAB_MIN and < TAB_MAX) return SDL_SCANCODE_TAB;

        if (Page != Page.Games && x is >= GAME_MIN and < GAME_MAX) return SDL_SCANCODE_C;

        if (Page != Page.Extras && x is >= CONFIRM_LEFT and < CONFIRM_RIGHT) return SDL_SCANCODE_RETURN;

        return SDL_SCANCODE_UNKNOWN;
    }

    private SDL_Scancode _ClickSidebar(float x, float y, ScreenMode mode, ref int selected)
    {
        if (y >= SIDE_TOP && y < SIDE_TOP + SIDE_STEP * Game.All.Length && x is >= SIDE_LEFT and < SIDE_RIGHT)
        {
            int slot = (int)(y - SIDE_TOP) / SIDE_STEP;
            if ((y - SIDE_TOP) % SIDE_STEP < SIDE_HEIGHT)
            {
                selected = slot;
                _row = FIRST_ROW;
            }
        }
        else if (Page == Page.Settings) return _ClickSetting(x, y, mode, selected);

        return SDL_SCANCODE_UNKNOWN;
    }

    private SDL_Scancode _ClickSetting(float x, float y, ScreenMode mode, int selected)
    {
        int row = _RowAt(x, y, selected);
        if (row >= 0)
        {
            _row = row;
            if (row == _RowCount(selected) - 1) return SDL_SCANCODE_RETURN;

            return x - _RowLeft(row, y) is >= PREVIOUS_LEFT and < PREVIOUS_RIGHT ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;
        }

        if (x >= PREVIEW_X + LAYOUT_LEFT && x < PREVIEW_X + LAYOUT_RIGHT && y is >= LAYOUT_TOP and < LAYOUT_BOTTOM)
        {
            _row = FIRST_ROW;
            int pick = (int)(x - PREVIEW_X - LAYOUT_LEFT) / LAYOUT_STEP;
            if (pick != (int)mode) return pick == (int)mode.Next() ? SDL_SCANCODE_RIGHT : SDL_SCANCODE_LEFT;
        }

        return SDL_SCANCODE_UNKNOWN;
    }
}
