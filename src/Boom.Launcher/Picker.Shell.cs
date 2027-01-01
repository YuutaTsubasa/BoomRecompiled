using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private void _DrawShell(GameFiles?[] files, int selected, bool controller, ScreenMode mode, int scale, GameRenderer renderer)
    {
        if (Page != Page.Games)
        {
            _Box(BLACK, BLACK, _layout.Width, _layout.Height, BLACK, SHADE_ALPHA);
            _Plate(BLACK, BLACK, _layout.Width, HEADER_HEIGHT + _layout.Top, INK, INK, opacity: HEADER_ALPHA, bottomAlpha: BLACK);
            _Viewport(_layout.Left, _layout.Top);
            _Sidebar(selected, files);
            if (Extras == null && Mods?.Conflict == null) _Heading(selected, files[selected]);
            if (Page == Page.Settings)
            {
                _Options(selected, mode, scale, files[selected] != null, renderer);
                _Preview(selected, mode, files[selected] != null, controller);
            }
            else if (Mods is { } mods) _DrawMods(mods, _Accent(selected));
            else if (Extras is { } extra) _DrawExtras(extra, selected, files[selected], controller, scale);
            else _Controls(selected, controller);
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

        _Tabs(selected, controller);
    }

    private void _Tabs(int selected, bool controller)
    {
        Array.ForEach(_tabs, tab =>
        {
            bool on = tab.Page == Page;
            _Text(tab.Center, TAB_Y, TAB_SIZE, tab.Label, on ? WHITE : QUIET, face: Face.BlackItalic);
            if (on) _Brush(tab.Center - tab.Width / HALVES, HEADER_UNDERLINE_Y, tab.Width, UNDERLINE_HEIGHT, _Accent(selected));
        });
        if (MobileHost.Active && !controller)
        {
            _Chevron(PREV_X, TAB_MIDLINE, -ADVANCE, WHITE);
            _Chevron(_nextX, TAB_MIDLINE, ADVANCE, WHITE);
            return;
        }

        var map = Editor == null ? MenuControls : ControlEditor.NAVIGATION;
        string Label(ControlId id) => _KeyLabel(controller, Prompts.Label(map.Pad(id)), KeyName(map.Key(id)));
        _Keycap(PREV_X, TAB_MIDLINE, Label(ControlId.Previous));
        _Keycap(_nextX, TAB_MIDLINE, Label(ControlId.Next));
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

    private void _Sidebar(int selected, GameFiles?[] files)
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

            if (_DrawSideArt(i, y, files[i], on)) return;

            uint text = on ? WHITE : QUIET;
            if (i == ADVANCE)
            {
                _Text(NAME_X, y+FIRST_LINE, NAME_SIZE, CRYSTAL_FIRST, text, ACTIVE_ALPHA, Face.BlackItalic, true);
                _Text(NAME_X, y+SECOND_LINE, NAME_SIZE, CRYSTAL_LAST, text, ACTIVE_ALPHA, Face.BlackItalic, true);
            }
            else _Text(NAME_X, y+CENTERED_LINE, NAME_SIZE, Game.All[i].Name, text, NAME_LIMIT, Face.BlackItalic, true);
        });
    }

    private string _Aspect => Video.Wide ? WIDE_LABEL : FIXED_LABEL;
    private const string PAUSED_RATE = "Paused";
    private string _Rate => Native60
        ? PAUSED_RATE
        : Video.Rate == VideoOptions.NATIVE
            ? ORIGINAL_LABEL
            : Video.Rate + RATE_SUFFIX;
    private string _WindowMode => Fullscreen ? FULLSCREEN_LABEL : WINDOWED_LABEL;
    private const string ADVANCED_LABEL = "Advanced Options", ADVANCED_HINT = "Open Improvement in Extras for background and graphics options.";
    private const string TV_SCALE = "TV Resolution", SHADOW_SCALE = "Shadow Maps";
    private const string ORIGINAL_SCALE = "1× Native", HIGH_SCALE = "2× Native";
    private const string TV_NOTE = "Higher TV resolution uses more GPU memory.";
    private const string SHADOW_NOTE = "Increase shadow detail at a higher GPU cost.";
    private static string _ScaleLabel(bool doubled) => doubled ? HIGH_SCALE : ORIGINAL_SCALE;
    private string _ImportLabel(bool bound)
    {
        if (InGame) return ConfirmLeave ? CONFIRM_EXIT : EXIT_GAME;

        if (MobileHost.Active) return bound ? REFRESH_LABEL : IMPORT_LABEL;

        return bound ? CHANGE_LABEL : CHOOSE_ROM_LABEL;
    }

    private string _LayoutLabel(int selected) =>
        Coop && InGame && selected == LYRIC_INDEX ? COOP_LAYOUT : LAYOUT_LABEL;

    private void _Options(int selected, ScreenMode mode, int scale, bool bound, GameRenderer renderer)
    {
        var rows = _Rows(selected);
        int row = FIRST_ROW;
        Array.ForEach(rows, action =>
        {
            var (label, value) = action switch
            {
                MenuAction.Aspect or MenuAction.Interpolation or MenuAction.Scale or MenuAction.TvScale or MenuAction.ShadowScale
                    => _GraphicsValue(action, scale),
                MenuAction.Photo => (PHOTO_LABEL, string.Empty),
                MenuAction.Advanced => (ADVANCED_LABEL, string.Empty),
                MenuAction.WindowMode => (WINDOW_LABEL, _WindowMode),
                MenuAction.Layout => (_LayoutLabel(selected), mode.Label()),
                MenuAction.MainDisplay => (MAIN_DISPLAY, _DisplayLabel(Displays.Main)),
                MenuAction.TouchDisplay => (TOUCH_DISPLAY, _DisplayLabel(Displays.Touch)),
                MenuAction.Swap => (SWAP_LABEL, KeyName(MenuControls.Key(ControlId.Swap))),
                MenuAction.Renderer => (RENDERER_LABEL, _RendererLabel(renderer)),
                MenuAction.Export => (MOBILE_EXPORT, TARGETS[ExportTarget]),
                _ => (_ImportLabel(bound), string.Empty)
            };
            _Option(selected, row++, action, label, value);
        });
        var note = _SettingNote(selected, rows[_row], mode, renderer);
        _Text(NOTE_X, ROW_TOP+_RowStep*rows.Length+NOTE_GAP, NOTE_SIZE, note, QUIET, NOTE_LIMIT, alignLeft: true);
    }

    private (string Label, string Value) _GraphicsValue(MenuAction action, int scale) => action switch
    {
        MenuAction.Aspect => (ASPECT_LABEL, _Aspect),
        MenuAction.Interpolation => (INTERPOLATION_LABEL, _Rate),
        MenuAction.Scale => (SCALE_LABEL, scale + NATIVE_LABEL),
        MenuAction.TvScale => (TV_SCALE, _ScaleLabel(Video.DoubleTv)),
        MenuAction.ShadowScale => (SHADOW_SCALE, _ScaleLabel(Video.DoubleShadows)),
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    private static string _RendererLabel(GameRenderer renderer) => renderer switch
    {
        GameRenderer.Vulkan => VULKAN_LABEL,
        GameRenderer.Zink => ZINK_LABEL,
        _ => Library.NativePlatform ? OPEN_GL_LABEL : DEFAULT_LABEL
    };

    private static string _RendererNote(GameRenderer renderer)
    {
        if (!Library.NativePlatform) return ZINK_NOTE;

        return renderer == GameRenderer.Vulkan ? NATIVE_NOTE : SETUP_NOTE;
    }

    private const string ASPECT_LABEL = "Aspect Ratio", WIDE_LABEL = "Widescreen", FIXED_LABEL = "16:9";
    private const string INTERPOLATION_LABEL = "Interpolation", ORIGINAL_LABEL = "Native", RATE_SUFFIX = " FPS";
    private const string RATE_NOTE = "Generates intermediate frames. Adds display latency.";
    private const string WIDE_NOTE = "Expand the 3D view on supported stages.";
    private string _SettingNote(int selected, MenuAction action, ScreenMode mode, GameRenderer renderer)
    {
        if (action == MenuAction.Photo) return PHOTO_HINT;

        if (action == MenuAction.Advanced) return ADVANCED_HINT;

        if (action == MenuAction.Export)
            return Game.All[selected].WiiU && ExportTarget != TARGETS.Length - STEP ? DISC_EXPORT_NOTE : EXPORT_NOTE;

        if (InGame && action == MenuAction.Bind) return ConfirmLeave ? EXIT_NOTE : RETURN_NOTE;

        if (InGame && action == MenuAction.Renderer) return NEXT_START;

        if (action is MenuAction.Scale or MenuAction.Aspect or MenuAction.Interpolation or MenuAction.TvScale or MenuAction.ShadowScale)
            return _GraphicsNote(action);

        return MobileHost.Active ? _MobileSettingNote(selected, action) : _DesktopSettingNote(selected, action, mode, renderer);
    }

    private static string _MobileSettingNote(int selected, MenuAction action) => action switch
        {
            MenuAction.Layout => MobileHost.Ios ? IOS_NOTE : ANDROID_NOTE,
            MenuAction.Bind => MobileHost.ImportMessage(Game.All[selected]),
            _ => RENDER_NOTE
        };

    private string _DesktopSettingNote(int selected, MenuAction action, ScreenMode mode, GameRenderer renderer)
    {
        if (action == MenuAction.Bind) return Game.All[selected].WiiU ? SOURCE_NOTE : GameFiles.CARD_REQUIREMENTS;

        if (action == MenuAction.WindowMode) return WINDOW_HINT;

        if (action == MenuAction.Renderer) return _RendererNote(renderer);

        if (action == MenuAction.Layout && mode == ScreenMode.Windows) return WINDOWS_NOTE;

        if (Dual && action is MenuAction.Layout or MenuAction.MainDisplay or MenuAction.TouchDisplay or MenuAction.Swap)
            return _displayLabels.Length < HALVES ? SINGLE_DISPLAY_NOTE : DUAL_NOTE;

        if (Game.All[selected].WiiU) return WII_NOTE;

        return mode == ScreenMode.Single ? RENDER_NOTE : SINGLE_NOTE;
    }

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
        else if (action is not (MenuAction.Bind or MenuAction.Advanced or MenuAction.Photo))
        {
            if (!_Paused(action)) _Chevron(x+PREV_ARROW_X, content+ARROW_MID, -ADVANCE, text);
            _Text(x+VALUE_X, content+OPTION_TOP, OPTION_SIZE, value, text, VALUE_LIMIT, Face.ExtraBold);
        }

        _RowIcon(action, x+ICON_X, content+ICON_Y, on ? INK : QUIET);
        var limit = action switch
        {
            MenuAction.Advanced or MenuAction.Photo => NEXT_ARROW_X - LABEL_X - PADDING,
            MenuAction.Layout => PREV_ARROW_X - LABEL_X - PADDING,
            _ => LABEL_LIMIT
        };
        _Text(x+LABEL_X, content+OPTION_TOP, OPTION_SIZE, label, text, limit, Face.ExtraBold, true);
        if (_Paused(action)) return;

        _Chevron(x+NEXT_ARROW_X, content+ARROW_MID, ADVANCE, text);
    }

    private void _Preview(int selected, ScreenMode mode, bool ready, bool controller)
    {
        const int x = PREVIEW_X, y = PREVIEW_Y;
        uint accent = _Accent(selected);
        const float left = x+24;
        _Plate(x, y-PREVIEW_RISE, PREVIEW_WIDTH, PREVIEW_HEIGHT, INK, INK, opacity: PREVIEW_ALPHA);
        _GameHeading(selected, left, y-HEADING_RISE, PREVIEW_SIZE, PREVIEW_LIMIT, PREVIEW_LABEL, WHITE, true);
        bool tv = Game.All[selected].WiiU;
        if (mode == ScreenMode.Windows) _WindowPreview(selected, ready, tv);
        else if (mode == ScreenMode.DualFullscreen) _DualPreview(selected, ready, tv);
        else _Layout(selected, mode, ready, tv);

        var layouts = Game.Layouts;
        Array.ForEach(layouts, i => _LayoutIcon(mode, accent, i, layouts.Length));
        _Box(RULE_LEFT, RULE_TOP, RULE_LENGTH, RULE_HEIGHT, QUIET, RULE_ALPHA);
        if (MobileHost.Active)
        {
            _Text(x + PREVIEW_WIDTH / HALVES, LABEL_TOP, SMALL_SIZE, LAYOUT_HINT);
            return;
        }

        _GameShortcut(TOUCH_KEY, controller, ControlId.Expand);
        _Text(TOUCH_X, LABEL_TOP, SMALL_SIZE, tv ? PAD_LABEL : TOUCH_LABEL);
        _GameShortcut(CYCLE_KEY, controller, ControlId.Cycle);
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

}
