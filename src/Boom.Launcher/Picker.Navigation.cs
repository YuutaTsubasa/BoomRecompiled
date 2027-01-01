using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal enum Page { Games, Settings, Controls, Mods, Extras, Title }
internal enum MenuAction { None, Play, Export, Bind, WindowMode, Layout, Aspect, Interpolation, MainDisplay, TouchDisplay, Swap, Scale, TvScale, ShadowScale, Renderer, Mod, Resume, Quit, Advanced, AddOn, Photo, JoinRoom }

internal sealed unsafe partial class Picker
{
    private readonly record struct HeaderTab(Page Page, string Label, float Width, float Center, float Right);
    public Page Page { get; private set; }
    private bool _PausedSetting(int selected) => Page == Page.Settings && _Paused(_Rows(selected)[_row]);
    private bool _Paused(MenuAction action) => Native60 && action == MenuAction.Interpolation;
    internal bool Native60 { private get; set; }
    internal VideoOptions Video { private get; set; }
    internal bool Fullscreen { get; set; }
    internal bool InGame { get; set; }
    internal bool ConfirmLeave { get; set; }
    private int _row;
    internal bool FromSettings { get; private set; }
    private bool _TitleReady(int selected) => _widths[selected] >= WIDTH - TITLE_TOLERANCE;
    private const int ROW_TOP = 294, ROW_STEP = 67, ROW_HEIGHT = 63;
    private const int SIDE_TOP = 212, SIDE_STEP = 88;
    private const int PREVIEW_X = 810, PREVIEW_Y = 183;
    private readonly HeaderTab[] _menuTabs, _pauseTabs;
    private HeaderTab[] _tabs => InGame ? _pauseTabs : _menuTabs;

    private HeaderTab[] _LayoutTabs(bool playing)
    {
        const int desktopWidth = 775, pauseWidth = 736, mobileWidth = 552;
        (Page[] pages, int span) = (MobileHost.Active, playing) switch
        {
            (true, _) => (new[] { Page.Games, Page.Settings, Page.Extras }, mobileWidth),
            (_, true) => (new[] { Page.Games, Page.Settings, Page.Controls, Page.Extras }, pauseWidth),
            _ => (new[] { Page.Games, Page.Settings, Page.Controls, Page.Mods, Page.Extras }, desktopWidth)
        };
        string Label(Page page) => page switch
        {
            Page.Games => playing ? RESUME : GAMES_TAB,
            Page.Settings => SETTINGS_TAB,
            Page.Controls => CONTROLS_TAB,
            Page.Mods => MODS_TAB,
            _ => EXTRAS_TAB
        };

        var labels = pages.Select(Label).ToArray();
        var widths = labels.Select(label => _TextWidth(label, Face.BlackItalic) * TAB_SIZE / _metrics.Em).ToArray();
        float gap = (span - widths.Sum()) / pages.Length;
        float right = TAB_LEFT;
        return pages.Select((page, i) =>
        {
            float cell = widths[i] + gap;
            right += cell;
            return new HeaderTab(page, labels[i], widths[i], right - cell / HALVES, right);
        }).ToArray();
    }

    public void Open(Page page, int selected = LYRIC_INDEX)
    {
        Mods = null;
        Extras = null;
        FromSettings = false;
        var local = page == Page.Controls && selected == LYRIC_INDEX ? _local : null;
        local?.Slots.Refresh();
        Editor = page == Page.Controls ? new ControlEditor(MenuControls, _profiles[selected], Game.All[selected], local) : null;
        Page = page;
        _row = FIRST_ROW;
    }

    private static MenuAction[] _WithAdvanced(MenuAction[] rows) => MobileHost.Active
        ? rows
        : [.. rows[..^STEP], MenuAction.Advanced, MenuAction.Bind];

    private static readonly MenuAction[] TV_OPTIONS = _WithAdvanced(_TvOptions());
    private static MenuAction[] _TvOptions()
    {
        List<MenuAction> rows = [MenuAction.Layout, MenuAction.Aspect, MenuAction.Interpolation];
        if (!MobileHost.Active) rows.AddRange([MenuAction.TvScale, MenuAction.ShadowScale]);
        if (Library.RendererSetting) rows.Add(MenuAction.Renderer);
        rows.Add(MenuAction.Bind);
        return rows.ToArray();
    }

    private static readonly MenuAction[] HANDHELD_OPTIONS = _WithAdvanced(Library.RendererSetting
        ? [MenuAction.Layout, MenuAction.Aspect, MenuAction.Interpolation, MenuAction.Scale, MenuAction.Renderer, MenuAction.Bind]
        : [MenuAction.Layout, MenuAction.Aspect, MenuAction.Interpolation, MenuAction.Scale, MenuAction.Bind]);

    private static MenuAction[] _DualRows(MenuAction[] rows) =>
        [MenuAction.Layout, MenuAction.MainDisplay, MenuAction.TouchDisplay, MenuAction.Swap, .. rows[STEP..]];
    private static readonly MenuAction[] TV_DUAL = _DualRows(TV_OPTIONS), HANDHELD_DUAL = _DualRows(HANDHELD_OPTIONS);

    private static MenuAction[] _WindowRows(MenuAction[] rows) =>
        MobileHost.Active ? rows : [MenuAction.Layout, MenuAction.WindowMode, .. rows[STEP..]];
    private static readonly MenuAction[] TV_WINDOW = _WindowRows(TV_OPTIONS), HANDHELD_WINDOW = _WindowRows(HANDHELD_OPTIONS);

    private bool _CanExport => LocalBuild.Portable && !InGame;
    private const int EXPORT_EDGE = 440;
    private static readonly string[] TARGETS = ["Android", "iOS", "Make IPA"];
    public int ExportTarget { get; private set; }

    private MenuAction[] _Rows(int selected)
    {
        var rows = _GameRows(selected);
        if (_CanPhoto(selected)) return [.. rows[..^STEP], MenuAction.Photo, MenuAction.Bind];

        return _CanExport ? [.. rows, MenuAction.Export] : rows;
    }

    private MenuAction[] _GameRows(int selected)
    {
        if (Game.All[selected].WiiU) return Dual ? TV_DUAL : TV_WINDOW;

        return Dual ? HANDHELD_DUAL : HANDHELD_WINDOW;
    }

    private int _RowCount(int selected) => _GameRows(selected).Length + (_CanExport || _CanPhoto(selected) ? STEP : ORIGIN);
    private static int _Wrap(int value, int delta, int count) => (value + delta + count) % count;

    public MenuAction Navigate(SDL_Scancode key, ref int selected, out int delta)
    {
        delta = key is SDL_SCANCODE_LEFT or SDL_SCANCODE_A or SDL_SCANCODE_UP or SDL_SCANCODE_W or SDL_SCANCODE_Q ? -STEP : STEP;
        var confirm = key is SDL_SCANCODE_SPACE or SDL_SCANCODE_RETURN or SDL_SCANCODE_Z;
        if (ConfirmLeave) return confirm ? MenuAction.Bind : MenuAction.None;

        if (Extras is { Confirming: true } restore) return _ConfirmBackup(restore, key, delta, confirm);

        if (Mods is { Confirming: true } dialog) return _ConfirmRemoval(dialog, key, delta, confirm);

        if (Mods is { Conflict: not null } details) return _NavigateConflicts(details, key, delta, confirm);

        return _PageKey(key, ref selected, delta, confirm);
    }

    private MenuAction _PageKey(SDL_Scancode key, ref int selected, int delta, bool confirm)
    {
        if (InGame && key == SDL_SCANCODE_C) return MenuAction.None;

        if (key == SDL_SCANCODE_F4 && Page == Page.Settings && Dual) return MenuAction.Swap;

        if (key is SDL_SCANCODE_ESCAPE or SDL_SCANCODE_AC_BACK)
            return _Back(selected);

        if (Page == Page.Title) return _TitleAction(confirm, selected);

        return _NavigateMenu(key, ref selected, delta, confirm);
    }

    private MenuAction _TitleAction(bool confirm, int selected) =>
        confirm && _TitleReady(selected) ? MenuAction.Play : MenuAction.None;

    private static bool _Vertical(SDL_Scancode key) => key is SDL_SCANCODE_UP or SDL_SCANCODE_W or SDL_SCANCODE_DOWN or SDL_SCANCODE_S;
    private static bool _Horizontal(SDL_Scancode key) => key is SDL_SCANCODE_LEFT or SDL_SCANCODE_A or SDL_SCANCODE_RIGHT or SDL_SCANCODE_D;

    private MenuAction _NavigateMenu(SDL_Scancode key, ref int selected, int delta, bool confirm)
    {
        bool vertical = _Vertical(key), horizontal = _Horizontal(key);
        if (Extras is { } extra && (vertical || horizontal || confirm))
        {
            if (confirm && extra.Current == ExtraSection.Online) return _OnlineAction(extra);

            if (confirm && extra.Current == ExtraSection.Improvement && extra.Actionable)
            {
                if (extra.Item == Improvement.AddOn) return MenuAction.AddOn;

                var action = _GraphicsAction(extra.Item);
                if (action != MenuAction.None) return action;
            }

            extra.Move(delta, vertical, horizontal, confirm);
            return MenuAction.None;
        }

        return _NavigateTab(key, ref selected, delta, confirm, vertical, horizontal);
    }

    private MenuAction _NavigateTab(SDL_Scancode key, ref int selected, int delta, bool confirm, bool vertical, bool horizontal)
    {
        if (key == SDL_SCANCODE_TAB) Open(Page == Page.Settings ? Page.Games : Page.Settings);
        else if (key is SDL_SCANCODE_Q or SDL_SCANCODE_E)
        {
            int index = Array.FindIndex(_tabs, tab => tab.Page == Page);
            Open(_tabs[_Wrap(index, delta, _tabs.Length)].Page, selected);
        }
        else if (Mods is { } mods && key != SDL_SCANCODE_C) return _NavigateMods(mods, delta, vertical, horizontal, confirm);
        else if (key == SDL_SCANCODE_C || !InGame && Page != Page.Settings && (vertical || horizontal))
        {
            selected = _Wrap(selected, delta, Game.All.Length);
            _row = FIRST_ROW;
        }
        else if (Page == Page.Games && confirm) return MenuAction.Play;
        else if (Page == Page.Settings) return _Adjust(selected, delta, vertical, horizontal, confirm);

        return MenuAction.None;
    }

    private MenuAction _Back(int selected)
    {
        if (FromSettings)
        {
            Open(Page.Settings, selected);
            _row = Array.IndexOf(_Rows(selected), MenuAction.Advanced);
            return MenuAction.None;
        }

        if (Page == Page.Games) return MobileHost.Ios ? MenuAction.None : MenuAction.Quit;

        Open(Page.Games);
        return MenuAction.None;
    }

    private MenuAction _Adjust(int selected, int delta, bool vertical, bool horizontal, bool confirm)
    {
        if (vertical) _row = _Wrap(_row, delta, _RowCount(selected));
        if (!confirm && !horizontal) return MenuAction.None;

        var action = _Rows(selected)[_row];
        if (action == MenuAction.Photo)
        {
            if (confirm) _OpenPhoto();
            return MenuAction.None;
        }

        if (action == MenuAction.Advanced)
        {
            if (!confirm) return MenuAction.None;

            Open(Page.Extras, selected);
            FromSettings = true;
            return MenuAction.None;
        }

        if (action == MenuAction.Export && horizontal)
        {
            ExportTarget = _Wrap(ExportTarget, delta, TARGETS.Length);
            return MenuAction.None;
        }

        return action == MenuAction.Bind && !confirm ? MenuAction.None : action;
    }

    private const int DESKTOP_STEP = 46, NOTE_RESERVE = 32, SPACING_DIVISOR = 8;
    private int _RowStep => MobileHost.Active
        ? ROW_STEP
        : Math.Min(DESKTOP_STEP, (FOOTER - ROW_TOP - NOTE_RESERVE) / _RowCount(_activeGame));
    private int _RowHeight => MobileHost.Active ? ROW_HEIGHT : _RowStep - _RowStep / SPACING_DIVISOR;

    private int _RowAt(float x, float y, int selected)
    {
        var row = (int)((y - ROW_TOP) / _RowStep);
        float left = _RowLeft(row, y);
        return y >= ROW_TOP && row < _RowCount(selected) && y < ROW_TOP + row * _RowStep + _RowHeight
            && x >= left && x < left + ROW_WIDTH ? row : MISSING_ROW;
    }

    private float _RowLeft(int row, float y) => ROW_ORIGIN - row * ROW_INDENT - (y - ROW_TOP - row * _RowStep) * ROW_SLOPE;

    public void Hover(float x, float y, int selected)
    {
        if (Page != Page.Settings || ConfirmLeave) return;

        int row = _RowAt(x, y, selected);
        if (row < 0) return;

        _row = row;
    }

    private static int _LayoutLeft(int count) => PREVIEW_X + (PREVIEW_WIDTH - LAYOUT_STEP * count) / HALVES;

    public ScreenMode? ClickLayout(float x, float y, ScreenMode[] layouts)
    {
        var left = _LayoutLeft(layouts.Length);
        if (Page != Page.Settings || x < left || x >= left + LAYOUT_STEP * layouts.Length ||
            y is < LAYOUT_TOP or >= LAYOUT_BOTTOM) return null;

        _row = FIRST_ROW;
        return layouts[(int)(x - left) / LAYOUT_STEP];
    }

    internal SDL_Scancode ConfirmClick(float x, float y, int selected) =>
        _RowAt(x, y, selected) == _row || y >= FOOTER && x is >= CONFIRM_LEFT and < CONFIRM_RIGHT
            ? SDL_SCANCODE_RETURN : SDL_SCANCODE_ESCAPE;

    public SDL_Scancode Click(float x, float y, ref int selected)
    {
        if (x is < 0 or >= WIDTH || y is < 0 or >= HEIGHT) return SDL_SCANCODE_UNKNOWN;

        if (Mods is { Confirming: true } dialog) return _ClickRemoval(dialog, x, y);

        if (Mods?.Conflict != null) return _ClickConflicts(x, y);

        if (Extras is { Confirming: true } restore) return _ClickBackup(restore, x, y);

        return _ClickPage(x, y, ref selected);
    }

    private SDL_Scancode _ClickPage(float x, float y, ref int selected)
    {
        if (Page == Page.Title)
            return y >= FOOTER && x < BACK_EDGE ? SDL_SCANCODE_ESCAPE : SDL_SCANCODE_RETURN;

        if (Page != Page.Games && y is >= TAB_TOP and < TAB_BOTTOM) return _ClickTab(x, y, selected);

        if (y >= FOOTER) return _ClickFooter(x, selected);

        if (Extras is { } extra && x >= GUIDE_X) return _ClickExtra(extra, x, y);

        if (Page != Page.Games) return _ClickSidebar(x, y, ref selected);

        selected = _TileIndex(x);
        return SDL_SCANCODE_RETURN;
    }

    private int _TileIndex(float x)
    {
        if (x < _widths[0]) return LYRIC_INDEX;

        return x < _widths[0] + _widths[CRYSTAL_INDEX] ? CRYSTAL_INDEX : ICE_INDEX;
    }

    private SDL_Scancode _ClickTab(float x, float y, int selected)
    {
        x += (y - TAB_MIDLINE) * TAB_SLOPE;
        if (x < TAB_LEFT) return x >= TAB_LEFT - TAB_WING ? SDL_SCANCODE_Q : SDL_SCANCODE_UNKNOWN;

        int index = Array.FindIndex(_tabs, tab => x < tab.Right);
        if (index >= ORIGIN) Open(_tabs[index].Page, selected);
        else if (x < _tabs[^STEP].Right + TAB_WING) return SDL_SCANCODE_E;

        return SDL_SCANCODE_UNKNOWN;
    }

    private SDL_Scancode _ClickFooter(float x, int selected)
    {
        if (x >= BACK_LEFT) return SDL_SCANCODE_ESCAPE;

        if (x is >= NAV_LEFT and < NAV_RIGHT) return SDL_SCANCODE_DOWN;

        if (Mods != null && x is >= SETTING_LEFT and < SETTING_RIGHT)
            return Mods.Actions ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;

        if (x is >= SETTING_LEFT and < SETTING_RIGHT && _Adjustable(selected))
            return x < SETTING_SPLIT ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;

        return _ClickAction(x);
    }

    private bool _Adjustable(int selected) => Extras != null || Page == Page.Settings && !_Paused(_Rows(selected)[_row]) &&
        _Rows(selected)[_row] is not (MenuAction.Advanced or MenuAction.Bind or MenuAction.Photo);

    private SDL_Scancode _ClickAction(float x)
    {
        if (Page == Page.Games && x is >= TAB_MIN and < TAB_MAX) return SDL_SCANCODE_TAB;

        if (Page != Page.Games && x is >= GAME_MIN and < GAME_MAX) return SDL_SCANCODE_C;

        if ((Page != Page.Extras || Extras?.Actionable == true) && x is >= CONFIRM_LEFT and < CONFIRM_RIGHT) return SDL_SCANCODE_RETURN;

        return SDL_SCANCODE_UNKNOWN;
    }

    private SDL_Scancode _ClickSidebar(float x, float y, ref int selected)
    {
        if (y >= SIDE_TOP && y < SIDE_TOP + SIDE_STEP * Game.All.Length && x is >= SIDE_LEFT and < SIDE_RIGHT)
        {
            if (InGame) return SDL_SCANCODE_UNKNOWN;

            int slot = (int)(y - SIDE_TOP) / SIDE_STEP;
            if ((y - SIDE_TOP) % SIDE_STEP < SIDE_HEIGHT)
            {
                selected = slot;
                _row = FIRST_ROW;
            }
        }
        else if (Page == Page.Settings) return _ClickSetting(x, y, selected);
        else if (Mods is { } mods) return _ClickMods(mods, x, y);

        return SDL_SCANCODE_UNKNOWN;
    }

    private SDL_Scancode _ClickSetting(float x, float y, int selected)
    {
        int row = _RowAt(x, y, selected);
        if (row >= 0)
        {
            _row = row;
            var action = _Rows(selected)[row];
            if (action is MenuAction.Bind or MenuAction.Advanced or MenuAction.Photo) return SDL_SCANCODE_RETURN;

            if (action == MenuAction.Export && x - _RowLeft(row, y) is < PREVIOUS_LEFT or >= PREVIOUS_RIGHT and < EXPORT_EDGE)
                return SDL_SCANCODE_RETURN;

            return x - _RowLeft(row, y) is >= PREVIOUS_LEFT and < PREVIOUS_RIGHT ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;
        }

        return SDL_SCANCODE_UNKNOWN;
    }
}
