using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string IMPROVEMENT_LABEL = "Improvement", TOGGLE_LABEL = "Toggle", CYCLE_VALUE = "Change";
    private const string MUTE_BACKGROUND = "Mute in background", PAUSE_BACKGROUND = "Pause in background";
    private const string MUTE_HINT = "Mute game audio when neither game window has focus.";
    private const string PAUSE_HINT = "Pause gameplay when neither game window has focus.";
    private const string IMPROVEMENT_RANGE = "{0} - {1}  /  {2}";
    private const string NO_FIXES = "No optional fixes available yet.";
    private const string BACKGROUND_GROUP = "BACKGROUND", GRAPHICS_GROUP = "GRAPHICS", FIX_GROUP = "BUG FIXES";
    private const string GLOBAL_SCOPE = "ALL GAMES", TITLE_SCOPE = "THIS GAME";
    private const int LIST_TOP = 218, LIST_BOTTOM = 575, GROUP_STEP = 34, OPTION_STEP = 50, OPTION_H = 44;
    private const int LIST_WIDTH = 915, LIST_INSET = 21, LIST_LABEL_W = 590, LIST_VALUE_W = 240;
    private const int LIST_VALUE_X = 1076, SCOPE_X = 1132, RANGE_X = 1150, RANGE_Y = 181, RANGE_W = 164;
    private const int ITEM_PAD = 9, GROUP_PAD = 6, GROUP_SIZE = 16, GROUP_W = 260;
    private const int TRACK_W = 7, TRACK_X = GUIDE_X + GUIDE_WIDTH - TRACK_W, TRACK_H = LIST_BOTTOM - LIST_TOP;

    private static readonly int[] VISIBLE_OFFSETS = Enumerable.Range(ORIGIN, ExtraPages.VISIBLE_ROWS).ToArray();

    private static string _ExtraAction(ExtraPages extra)
    {
        if (extra.CanRestore) return RESTORE_LABEL;

        return extra.Item is Improvement.Interpolation or Improvement.Scale ? CYCLE_VALUE : TOGGLE_LABEL;
    }

    private static MenuAction _GraphicsAction(Improvement item) => item switch
    {
        Improvement.Aspect => MenuAction.Aspect,
        Improvement.Interpolation => MenuAction.Interpolation,
        Improvement.Scale => MenuAction.Scale,
        Improvement.TvScale => MenuAction.TvScale,
        Improvement.ShadowScale => MenuAction.ShadowScale,
        _ => MenuAction.None
    };

    private static string _Group(Improvement item) => item switch
    {
        Improvement.Mute or Improvement.Pause => BACKGROUND_GROUP,
        Improvement.NoFixes => FIX_GROUP,
        _ => GRAPHICS_GROUP
    };

    private string _ImprovementHint(Improvement item) => item switch
    {
        Improvement.Mute => MUTE_HINT,
        Improvement.Pause => PAUSE_HINT,
        Improvement.NoFixes => string.Empty,
        _ => _GraphicsNote(_GraphicsAction(item))
    };

    private static int _OptionTop(ExtraPages page, int index)
    {
        if (index == page.ScrollTop) return LIST_TOP + GROUP_STEP;

        int previous = index - STEP;
        int gap = _Group(page.Items[previous]) == _Group(page.Items[index]) ? ORIGIN : GROUP_STEP;
        return _OptionTop(page, previous) + OPTION_STEP + gap;
    }

    private static bool _InList(float x, float y) =>
        x is >= GUIDE_X and < GUIDE_X + GUIDE_WIDTH && y is >= LIST_TOP and < LIST_BOTTOM;

    internal bool ScrollImprovements(float x, float y, int lines)
    {
        if (Extras is not { Current: ExtraSection.Improvement } page || !_InList(x, y) || lines == ORIGIN) return false;

        page.Scroll(lines);
        return true;
    }

    private static SDL_Scancode _ClickImprovement(ExtraPages page, float x, float y)
    {
        if (!_InList(x, y)) return SDL_SCANCODE_UNKNOWN;

        if (x >= GUIDE_X + LIST_WIDTH)
        {
            int target = (int)Math.Round((y - LIST_TOP) / TRACK_H * page.Items.Length - ExtraPages.VISIBLE_ROWS / (float)HALVES);
            page.Scroll(target - page.ScrollTop);
            return SDL_SCANCODE_UNKNOWN;
        }

        int row = Enumerable.Range(page.ScrollTop, ExtraPages.VISIBLE_ROWS)
            .FirstOrDefault(i => y - _OptionTop(page, i) is >= ORIGIN and < OPTION_H, -STEP);
        if (row < ORIGIN) return SDL_SCANCODE_UNKNOWN;

        page.SelectRow(row);
        return page.Actionable ? SDL_SCANCODE_RETURN : SDL_SCANCODE_UNKNOWN;
    }

    private void _DrawImprovements(ExtraPages page, uint accent, int scale)
    {
        string range = string.Format(IMPROVEMENT_RANGE, page.ScrollTop + STEP, page.ScrollTop + ExtraPages.VISIBLE_ROWS, page.Items.Length);
        _Text(RANGE_X, RANGE_Y, SECTION_SIZE, range, QUIET, RANGE_W, Face.ExtraBold);
        _Box(TRACK_X, LIST_TOP, TRACK_W, TRACK_H, QUIET, MUTED_ALPHA);
        float unit = TRACK_H / (float)page.Items.Length;
        _Box(TRACK_X, LIST_TOP + unit * page.ScrollTop, TRACK_W, unit * ExtraPages.VISIBLE_ROWS, accent);
        Array.ForEach(VISIBLE_OFFSETS, offset =>
        {
            int index = page.ScrollTop + offset;
            int y = _OptionTop(page, index);
            var item = page.Items[index];
            var group = _Group(item);
            if (index == page.ScrollTop || _Group(page.Items[index - STEP]) != group)
            {
                int header = y - GROUP_STEP + GROUP_PAD;
                _Text(GUIDE_X, header, GROUP_SIZE, group, accent, GROUP_W, Face.ExtraBold, true);
                _Text(SCOPE_X, header, HEAD_SIZE, group == BACKGROUND_GROUP ? GLOBAL_SCOPE : TITLE_SCOPE, QUIET, RANGE_W, Face.ExtraBold);
            }

            var (label, value) = item switch
            {
                Improvement.Mute => (MUTE_BACKGROUND, page.Muted ? MOD_ON : MOD_OFF),
                Improvement.Pause => (PAUSE_BACKGROUND, page.Paused ? MOD_ON : MOD_OFF),
                Improvement.NoFixes => (NO_FIXES, string.Empty),
                _ => _GraphicsValue(_GraphicsAction(item), scale)
            };
            _ImprovementRow(y, label, value, accent, page.Row == index);
        });
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, page.Message ?? _ImprovementHint(page.Item),
            page.Message == null ? QUIET : accent, GUIDE_WIDTH, alignLeft: true);
    }

    private void _ImprovementRow(int y, string label, string value, uint accent, bool active)
    {
        bool selected = active && value.Length != ORIGIN;
        uint ink = selected ? INK : WHITE;
        _Box(GUIDE_X, y, LIST_WIDTH, OPTION_H, selected ? PAPER : INK, PANEL_ALPHA);
        if (active) _Box(GUIDE_X, y, SECTION_GAP, OPTION_H, accent);
        _Text(GUIDE_X + LIST_INSET, y + ITEM_PAD, HISTORY_SIZE, label, value.Length == ORIGIN ? QUIET : ink,
            LIST_LABEL_W, Face.ExtraBold, true);
        if (value.Length == ORIGIN) return;

        _Text(LIST_VALUE_X, y + ITEM_PAD, HISTORY_SIZE, value, ink, LIST_VALUE_W, Face.ExtraBold);
    }
}
