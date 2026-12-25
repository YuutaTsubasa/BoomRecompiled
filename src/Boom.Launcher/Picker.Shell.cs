using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private void _DrawShell(GameFiles?[] files, int selected, bool controller, ScreenMode mode, int scale, GameRenderer renderer)
    {
        if (Page != Page.Games)
        {
            _Box(BLACK, BLACK, WIDTH, HEIGHT, BLACK, SHADE_ALPHA);
            _Plate(BLACK, BLACK, WIDTH, HEADER_HEIGHT, INK, INK, opacity: HEADER_ALPHA, bottomAlpha: BLACK);
            _Sidebar(selected);
            _Heading(selected);
            if (Page == Page.Settings)
            {
                _Options(selected, mode, scale, files[selected] != null, renderer);
                _Preview(selected, mode, files[selected] != null, renderer);
            }
            else _Controls(selected);
            _Header(selected, controller, files[selected] != null);
        }

        _FooterBar(selected, controller, files[selected] != null);
    }

    private void _Header(int selected, bool controller, bool ready)
    {
        bool rendered = false;
        if (ready) _DrawBrand(selected, ref rendered);
        if (!rendered) _Text(LOGO_X, LOGO_Y, LOGO_SIZE, SERIES_NAME, PAPER, LOGO_LIMIT, Face.BlackItalic);
        float strip = rendered ? STRIP_OFFSET : FALLBACK_OFFSET;
        _Brush(STRIP_LEFT, strip, STRIP_WIDTH, STRIP_HEIGHT, PAPER);
        _Text(WORD_X, strip+1, WORD_SIZE, PORT_NAME, INK, WORD_LIMIT, Face.BlackItalic);

        Array.ForEach(TABS, i =>
        {
            int cx = TAB_LEFT + TAB_WIDTH*i + TAB_WIDTH/HALVES;
            bool on = i == (int)Page;
            string label = i switch { 0 => InGame ? RESUME : GAMES_TAB, SETTINGS_INDEX => SETTINGS_TAB, _ => EXTRAS_TAB };
            _Text(cx, TAB_Y, TAB_SIZE, label, on ? WHITE : QUIET, TAB_LIMIT, Face.BlackItalic);
            if (on) _Brush(cx-HEADER_UNDERLINE_INSET, HEADER_UNDERLINE_Y, HEADER_UNDERLINE_WIDTH, UNDERLINE_HEIGHT, _Accent(selected));
        });
        _Keycap(PREV_X, TAB_MIDLINE, _KeyLabel(controller, PREV_BUTTON, PREV_KEY));
        _Keycap(NEXT_X, TAB_MIDLINE, _KeyLabel(controller, NEXT_BUTTON, NEXT_KEY));
    }

    private void _Crest(int i, float x, float y, float scale, bool on = true)
    {
        if (!on)
        {
            _Emblem(x, y, i, MUTED_LIGHT, MUTED_SHADE, scale);
            return;
        }

        uint accent = _Accent(i);
        _Emblem(x, y, i, accent, i switch { 0 => LYRIC_SHADE, CRYSTAL_INDEX => CRYSTAL_SHADE, _ => ICE_SHADE }, scale);
        if (i != CRYSTAL_INDEX) return;

        _Triangle(CRYSTAL_LIGHT, x, y - scale * SHARD_PEAK, x - scale * SHARD_SPAN,
            y - scale * SHARD_SHOULDER, x + scale * SHARD_OFFSET, y - scale * SHARD_RISE);
        _Triangle(CRYSTAL_SHADOW, x + scale * SHARD_OFFSET, y - scale * SHARD_RISE, x + scale * SHARD_SPAN,
            y - scale * SHARD_SHOULDER, x - scale * SHARD_TIP, y + scale * SHARD_BASE);
    }

    private void _Sidebar(int selected)
    {
        _Plate(-RAIL_LEFT, ORIGIN, RAIL_WIDTH, HEIGHT, INK, INK, -RAIL_LEAN, opacity: RAIL_ALPHA);
        _Plate(RULE_X, ORIGIN, RULE_WIDTH, HEIGHT, PAPER, PAPER, -RAIL_LEAN, opacity: SIDEBAR_RULE_ALPHA);
        Array.ForEach(Game.Indices, i =>
        {
            bool on = selected == i;
            int y = SIDE_TOP + SIDE_STEP * i;
            if (on)
            {
                _Plate(-ACTIVE_LEFT, y, ACTIVE_WIDTH, SIDE_HEIGHT, ORIGIN, ORIGIN, -ACTIVE_LEAN, opacity: ACTIVE_ALPHA);
                _Plate(ACCENT_WIDTH, y, ACCENT_WIDTH, SIDE_HEIGHT, _Accent(i), _Accent(i), -ACCENT_WIDTH);
                _Chevron(CHEVRON_X, y+CHEVRON_Y, ADVANCE, _Accent(i));
            }

            _Crest(i, CREST_X, y+CREST_Y, CREST_SCALE, on);
            uint text = on ? WHITE : QUIET;
            if (i == ADVANCE)
            {
                _Text(NAME_X, y+FIRST_LINE, NAME_SIZE, CRYSTAL_FIRST, text, ACTIVE_ALPHA, Face.BlackItalic, true);
                _Text(NAME_X, y+SECOND_LINE, NAME_SIZE, CRYSTAL_LAST, text, ACTIVE_ALPHA, Face.BlackItalic, true);
            }
            else _Text(NAME_X, y+CENTERED_LINE, NAME_SIZE, Game.All[i].Name, text, NAME_LIMIT, Face.BlackItalic, true);
        });
    }

    private void _Heading(int selected)
    {
        string name = Game.All[selected].Name;
        _Text(CATEGORY_X, CATEGORY_Y, CATEGORY_SIZE, Page == Page.Settings ? SETTINGS_HEADING : CONTROLS_HEADING,
            _Accent(selected), CATEGORY_LIMIT, Face.ExtraBold, true);
        _Text(SHADOW_X, SHADOW_Y, GAME_TITLE_SIZE, name, SHADOW_COLOR, HEADING_LIMIT, Face.BlackItalic, true);
        _Text(HEADING_X, GAME_TITLE_Y, GAME_TITLE_SIZE, name, WHITE, HEADING_LIMIT, Face.BlackItalic, true);
    }

    private void _Options(int selected, ScreenMode mode, int scale, bool bound, GameRenderer renderer)
    {
        var rows = _Rows(selected);
        int row = FIRST_ROW;
        Array.ForEach(rows, action =>
        {
            var (label, value) = action switch
            {
                MenuAction.Layout => (LAYOUT_LABEL, mode.Label()),
                MenuAction.MainDisplay => (MAIN_DISPLAY, _DisplayLabel(Displays.Main)),
                MenuAction.TouchDisplay => (TOUCH_DISPLAY, _DisplayLabel(Displays.Touch)),
                MenuAction.Swap => (SWAP_LABEL, SWAP_SHORTCUT),
                MenuAction.Scale => (SCALE_LABEL, scale + NATIVE_LABEL),
                MenuAction.Renderer => (RENDERER_LABEL, _RendererLabel(renderer)),
                MenuAction.Bind when InGame => (ConfirmLeave ? CONFIRM_EXIT : EXIT_GAME, string.Empty),
                _ => (bound ? CHANGE_LABEL : CHOOSE_ROM_LABEL, string.Empty)
            };
            _Option(selected, row++, action, label, value);
        });
        var note = _SettingNote(selected, rows[_row], mode, renderer);
        _Text(NOTE_X, ROW_TOP+_RowStep*rows.Length+NOTE_GAP, NOTE_SIZE, note, QUIET, NOTE_LIMIT, alignLeft: true);
    }

    private static string _RendererLabel(GameRenderer renderer) => renderer switch
    {
        GameRenderer.Vulkan => VULKAN_LABEL,
        GameRenderer.Zink => ZINK_LABEL,
        _ => Library.NativePlatform ? OPEN_GL_LABEL : DEFAULT_LABEL
    };

    private static string _RendererNote(int selected, ScreenMode mode, GameRenderer renderer)
    {
        if (!Library.NativePlatform) return ZINK_NOTE;

        if (Game.All[selected].WiiU && mode.Separate()) return SINGLE_WINDOW_NOTE;

        return renderer == GameRenderer.Vulkan ? NATIVE_NOTE : SETUP_NOTE;
    }

    private string _SettingNote(int selected, MenuAction action, ScreenMode mode, GameRenderer renderer)
    {
        if (InGame && action == MenuAction.Bind) return ConfirmLeave ? EXIT_NOTE : RETURN_NOTE;

        if (InGame && action is MenuAction.Scale or MenuAction.Renderer) return NEXT_START;

        if (action == MenuAction.Renderer) return _RendererNote(selected, mode, renderer);

        if (action == MenuAction.Layout && Game.All[selected].WiiU && renderer == GameRenderer.Vulkan)
            return SINGLE_WINDOW_NOTE;

        if (action == MenuAction.Layout && mode == ScreenMode.Windows) return WINDOWS_NOTE;

        if (Dual && action is MenuAction.Layout or MenuAction.MainDisplay or MenuAction.TouchDisplay or MenuAction.Swap)
            return _displayLabels.Length < HALVES ? SINGLE_DISPLAY_NOTE : DUAL_NOTE;

        if (Game.All[selected].WiiU) return WII_NOTE;

        return mode == ScreenMode.Single ? RENDER_NOTE : SINGLE_NOTE;
    }

    private static readonly int[] TABS = [0, 1, 2];

    private void _Option(int selected, int row, MenuAction action, string label, string value)
    {
        int y = ROW_TOP + _RowStep * row;
        int content = y + (_RowHeight - ROW_HEIGHT) / HALVES;
        float x = _RowLeft(row, y);
        bool on = _row == row;
        uint text = on ? INK : WHITE;
        if (on)
        {
            _Plate(x-SHADOW_XOFFSET, y+SHADOW_YOFFSET, SHADOW_WIDTH, _RowHeight, INK, INK, -ROW_LEAN, opacity: SHADOW_ALPHA);
            _Brush(x, y, ROW_WIDTH, _RowHeight, PAPER);
            _Plate(x-HIGHLIGHT_INSET, y-1, HIGHLIGHT_WIDTH, _RowHeight+BORDER_GROWTH, _Accent(selected), _Accent(selected), -HIGHLIGHT_LEAN);
        }
        else _Plate(x, y, ROW_WIDTH, _RowHeight, INK, INK, -ROW_LEAN, opacity: ROW_ALPHA);
        if (action == MenuAction.Swap) _Keycap(x+VALUE_X, content+ARROW_MID, value, _Accent(selected));
        else if (action != MenuAction.Bind)
        {
            _Chevron(x+PREV_ARROW_X, content+ARROW_MID, -ADVANCE, text);
            _Text(x+VALUE_X, content+OPTION_TOP, OPTION_SIZE, value, text, VALUE_LIMIT, Face.ExtraBold);
        }

        _RowIcon(action, x+ICON_X, content+ICON_Y, on ? INK : QUIET);
        _Text(x+LABEL_X, content+OPTION_TOP, OPTION_SIZE, label, text, LABEL_LIMIT, Face.ExtraBold, true);
        _Chevron(x+NEXT_ARROW_X, content+ARROW_MID, ADVANCE, text);
    }

    private void _Preview(int selected, ScreenMode mode, bool ready, GameRenderer renderer)
    {
        const int x = PREVIEW_X, y = PREVIEW_Y;
        uint accent = _Accent(selected);
        const float left = x+24;
        _Plate(x, y-PREVIEW_RISE, PREVIEW_WIDTH, PREVIEW_HEIGHT, INK, INK, opacity: PREVIEW_ALPHA);
        _Text(left, y-HEADING_RISE, PREVIEW_SIZE, PREVIEW_LABEL, WHITE, PREVIEW_LIMIT, Face.ExtraBold, true);
        bool tv = Game.All[selected].WiiU;
        if (mode == ScreenMode.Windows) _WindowPreview(selected, ready, tv);
        else if (mode == ScreenMode.DualFullscreen) _DualPreview(selected, ready, tv);
        else _Layout(selected, mode, ready, tv);

        var layouts = Game.All[selected].Layouts(renderer);
        Array.ForEach(layouts, i => _LayoutIcon(mode, accent, i, layouts.Length));
        _Box(RULE_LEFT, RULE_TOP, RULE_LENGTH, RULE_HEIGHT, QUIET, RULE_ALPHA);
        _Keycap(TOUCH_KEY, KEY_TOP, TOUCH_SHORTCUT);
        _Text(TOUCH_X, LABEL_TOP, SMALL_SIZE, tv ? PAD_LABEL : TOUCH_LABEL);
        _Keycap(CYCLE_KEY, KEY_TOP, CYCLE_SHORTCUT);
        _Text(CYCLE_X, LABEL_TOP, SMALL_SIZE, CYCLE_LABEL);
    }

    private static readonly int[] PAD_ROWS = [0, 1, 2];

    private void _LayoutIcon(ScreenMode mode, uint accent, ScreenMode icon, int count)
    {
        bool on = mode == icon;
        int cx = _LayoutLeft(count) + LAYOUT_STEP / HALVES + LAYOUT_STEP * (int)icon;
        uint color = on ? accent : QUIET;
        if (icon == ScreenMode.Single) _Monitor(cx, MONITOR_Y, color, ICON_SCALE);
        else if (icon == ScreenMode.Inset)
        {
            _Outline(cx-HALF_SCREEN, SCREEN_Y, LAYOUT_ICON_SCREEN_WIDTH, LAYOUT_ICON_SCREEN_HEIGHT, STROKE, color);
            _Box(cx-1, PAD_Y, PAD_WIDTH, PAD_HEIGHT, INK);
            _Outline(cx+SPLIT_GAP, INSET_Y, PANE_WIDTH, INSET_HEIGHT, STROKE, color);
        }
        else if (icon == ScreenMode.Windows)
        {
            const int offset = 25, overlap = 8, rise = 17, width = 33, height = 24, bar = 6;
            void Window(int x, int y)
            {
                _Box(x, y, width, height, INK);
                _Outline(x, y, width, height, STROKE, color);
                _Box(x, y, width, bar, color);
            }

            Window(cx-offset, MONITOR_Y-rise);
            Window(cx-overlap, MONITOR_Y+rise-height);
        }
        else if (icon == ScreenMode.DualFullscreen)
        {
            const int offset = 17;
            const float scale = .8f;
            _Monitor(cx-offset, MONITOR_Y, color, scale);
            _Monitor(cx+offset, MONITOR_Y, color, scale);
        }
        else
        {
            _Outline(cx-SPLIT_HALF, SPLIT_TOP, PANE_WIDTH, PANE_HEIGHT, STROKE, color);
            _Outline(cx+SPLIT_GAP, SPLIT_TOP, PANE_WIDTH, PANE_HEIGHT, STROKE, color);
        }

        if (on) _Brush(cx-UNDERLINE_INSET, UNDERLINE_Y, LAYOUT_ICON_UNDERLINE_WIDTH, LAYOUT_ICON_UNDERLINE_HEIGHT, accent);
        var caption = icon switch
        {
            ScreenMode.Single => SINGLE_LABEL,
            ScreenMode.Inset => INSET_LABEL,
            ScreenMode.Windows => WINDOWS_LABEL,
            ScreenMode.DualFullscreen => DUAL_LABEL,
            _ => SIDE_LABEL
        };
        _Text(cx, CAPTION_TOP, CAPTION_SIZE, caption, color, CAPTION_LIMIT);
    }

    private void _WindowPreview(int selected, bool ready, bool tv)
    {
        const int x = 840, y = 219, padX = 1048, padBottom = 407;
        const int mainWidth = 240, tvHeight = 135, topHeight = 144;
        const int padWidth = 160, padHeight = 90, touchHeight = 120;
        const int bar = 16, button = 6, inset = 11, gap = 10;
        void Window(int left, int top, int w, int h, bool pad)
        {
            _Box(left-BORDER, top-bar, w+PREVIEW_BORDER_GROWTH, h+bar+BORDER, QUIET);
            _Box(left+w-inset, top-inset, button, button, INK);
            _Box(left+w-inset-gap, top-inset, button, button, INK);
            _Screen(selected, ready, left, top, w, h, pad);
        }

        Window(x, y, mainWidth, tv ? tvHeight : topHeight, false);
        int height = tv ? padHeight : touchHeight;
        Window(padX, padBottom-height, padWidth, height, true);
    }

    private void _Layout(int selected, ScreenMode mode, bool ready, bool tv)
    {
        const float unit = .30f;
        const float left = PREVIEW_X+24, top = PREVIEW_Y+13;
        _Box(left-BORDER, top-BORDER, WIDTH*unit+PREVIEW_BORDER_GROWTH, HEIGHT*unit+PREVIEW_BORDER_GROWTH, QUIET);
        _Box(left, top, WIDTH*unit, HEIGHT*unit, PREVIEW_BLACK);
        void Screen(float dx, float dy, float w, float h, bool pad) =>
            _Screen(selected, ready, left+dx*unit, top+dy*unit, w*unit, h*unit, pad);

        if (mode == ScreenMode.SideBySide)
        {
            if (tv)
            {
                Screen(ORIGIN, TV_TOP, TV_WIDTH, TV_HEIGHT, false);
                Screen(TV_WIDTH, TV_TOP, TV_WIDTH, TV_HEIGHT, true);
            }
            else
            {
                Screen(ORIGIN, HANDHELD_TOP, MAIN_WIDTH, MAIN_HEIGHT, false);
                Screen(MAIN_WIDTH, TOUCH_HEIGHT, TOUCH_WIDTH, TOUCH_HEIGHT, true);
            }
        }
        else
        {
            if (mode == ScreenMode.Inset && !tv) Screen(INSET_LEFT, ORIGIN, INSET_WIDTH, LAYOUT_INSET_HEIGHT, false);
            else Screen(ORIGIN, ORIGIN, WIDTH, HEIGHT, false);
            if (mode == ScreenMode.Inset)
            {
                if (tv) Screen(PAD_X, LAYOUT_PAD_Y, LAYOUT_PAD_WIDTH, LAYOUT_PAD_HEIGHT, true);
                else Screen(LAYOUT_TOUCH_X, TOUCH_Y, TOUCH_WIDTH, TOUCH_HEIGHT, true);
            }
        }
    }

    private void _Screen(int selected, bool ready, float px, float py, float w, float h, bool pad)
    {
        uint accent = _Accent(selected);
        var area = new SDL_FRect { x = px, y = py, w = w, h = h };
        bool drawn = false;
        if (ready && !pad) _DrawMedia(selected, area, ref drawn, scenery: true);
        if (!drawn && ready && !pad && _art[selected] != null)
        {
            SDL_RenderTexture(_r, _art[selected], null, &area);
            drawn = true;
        }

        if (drawn) return;

        _Box(px, py, w, h, pad ? PAD_COLOR : MAIN_COLOR);
        if (pad)
        {
            Array.ForEach(PAD_ROWS, i =>
                _Box(px+w*BAR_X, py+h*(BAR_Y+i*BAR_GAP), w*BAR_FRACTION, h*SCREEN_BAR_HEIGHT, i == 0 ? accent : QUIET));
        }
        else
        {
            _Crest(selected, px+w*CENTER, py+h*CREST_POSITION, h*CREST_RATIO);
            _Text(px+w*CENTER, py+h*TITLE_POSITION, Math.Min(h*TITLE_RATIO,TITLE_MAX), ready ? PREVIEW_TITLE : UNBOUND_LABEL, WHITE, w-SCREEN_TITLE_MARGIN);
        }
    }

    private void _Controls(int selected)
    {
        bool tv = Game.All[selected].WiiU;
        _Plate(GUIDE_X, GUIDE_Y, GUIDE_WIDTH, GUIDE_HEIGHT, INK, INK, -GUIDE_LEAN, opacity: GUIDE_ALPHA);
        _Text(KEYBOARD_X, HEADING_Y, HEADING_SIZE, KEYBOARD_HEADING, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Text(DISPLAY_X, HEADING_Y, HEADING_SIZE, DISPLAY_HEADING, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Box(CONTROLS_RULE_LEFT, CONTROLS_RULE_TOP, RULE_THICKNESS, CONTROLS_RULE_LENGTH, QUIET, RULE_OPACITY);
        void Line(int x, int row, string key, string label)
        {
            int y = LINE_TOP+row*LINE_STEP;
            _Keycap(x-KEY_OFFSET, y, key);
            _Text(x+LABEL_OFFSET, y-LABEL_RISE, LABEL_SIZE, label, WHITE, CONTROLS_LABEL_LIMIT);
        }

        Line(KEY_COLUMN, MOVEMENT_ROW, tv ? MOVEMENT_KEYS : ARROW_KEYS, MOVE_LABEL);
        Line(KEY_COLUMN, RULE_THICKNESS, tv ? TV_ACTIONS : CTR_ACTIONS, ACTIONS_LABEL);
        Line(KEY_COLUMN, SHOULDER_ROW, tv ? TV_SHOULDERS : CTR_SHOULDERS, SHOULDERS_LABEL);
        Line(KEY_COLUMN, START_ROW, START_KEYS, tv ? PLUS_LABEL : START_LABEL);
        Line(KEY_COLUMN, LAST_ROW, tv ? MINUS_KEY : SELECT_KEY, tv ? MINUS_ACTION : SELECT_ACTION);
        Line(DISPLAY_COLUMN, MOVEMENT_ROW, OVERLAY_KEYS, OVERLAY_LABEL);
        Line(DISPLAY_COLUMN, RULE_THICKNESS, TOUCH_SHORTCUT, tv ? TOGGLE_PAD : TOGGLE_TOUCH);
        Line(DISPLAY_COLUMN, SHOULDER_ROW, CYCLE_SHORTCUT, CYCLE_HELP);
        Line(DISPLAY_COLUMN, START_ROW, MOUSE_LABEL, TOUCH_HELP);
        Line(DISPLAY_COLUMN, LAST_ROW, CLOSE_KEYS, CLOSE_LABEL);
    }

    private void _Keycap(float x, float y, string label, uint fill = WHITE)
    {
        float w = label.Length == SINGLE_CHAR ? SINGLE_WIDTH : Math.Max(KEYCAP_MIN_WIDTH, PADDING + label.Length * CHAR_WIDTH);
        float r = label.Length == SINGLE_CHAR ? ROUND_RADIUS : CORNER_RADIUS;
        _Plate(x-w/HALVES, y-ROUND_RADIUS, w, KEY_HEIGHT, fill, fill, radius: r);
        _Text(x, y-CHAR_WIDTH, KEYCAP_LABEL_SIZE, label, INK, w-MARGIN, Face.ExtraBold);
    }

    private string _ActionCaption(bool ready)
    {
        if (Page == Page.Settings) return CONFIRM_LABEL;

        return ready ? PLAY_LABEL : CHOOSE_ROM_LABEL;
    }

    private static string _KeyLabel(bool controller, string button, string key) => controller ? button : key;

    private void _FooterBar(int selected, bool controller, bool ready)
    {
        _Plate(ORIGIN, HEIGHT-FOOTER_FADE, WIDTH, FOOTER_FADE, ORIGIN, ORIGIN, opacity: ORIGIN, bottomAlpha: FOOTER_OPACITY);
        void Prompt(int x, string key, int labelX, string label, bool primary = false)
        {
            _Keycap(x, KEY_MID, key, primary ? _Accent(selected) : WHITE);
            _Text(labelX, FOOTER_BAR_LABEL_TOP, FOOTER_BAR_LABEL_SIZE, label, WHITE, FOOTER_BAR_LABEL_LIMIT);
        }

        Prompt(NAV_KEY, _KeyLabel(controller, GAMEPAD_ARROWS, ARROW_KEYS), NAV_LABEL, Page == Page.Settings ? NAVIGATE_LABEL : CHOOSE_LABEL);
        if (Page == Page.Games) Prompt(TAB_KEY, _KeyLabel(controller, SETTINGS_BUTTON, FOOTER_BAR_TAB_KEY), TAB_LABEL, SETTINGS_LABEL);
        if (Page == Page.Settings && _row != _RowCount(selected) - 1) Prompt(CHANGE_KEY, ADJUST_KEYS, FOOTER_BAR_CHANGE_LABEL, ADJUST_LABEL);
        if (!InGame && Page != Page.Games) Prompt(GAME_KEY, _KeyLabel(controller, CYCLE_BUTTON, FOOTER_BAR_GAME_KEY), GAME_LABEL, FOOTER_BAR_GAME_LABEL);
        if (Page != Page.Extras) Prompt(CONFIRM_KEY, _KeyLabel(controller, START_BUTTON, ENTER_KEY), FOOTER_BAR_CONFIRM_LABEL, _ActionCaption(ready), true);
        Prompt(BACK_KEY, _KeyLabel(controller, BACK_BUTTON, ESCAPE_KEY), FOOTER_BAR_BACK_LABEL, Page == Page.Games ? QUIT_LABEL : InGame ? RESUME_LABEL : BACK_LABEL);
    }
}
