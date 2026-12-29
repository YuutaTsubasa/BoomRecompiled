using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string IMPROVEMENT_LABEL = "Improvement", TOGGLE_LABEL = "Toggle", CYCLE_VALUE = "Change";
    private const string MUTE_BACKGROUND = "Mute in background", PAUSE_BACKGROUND = "Pause in background";
    private const string GAMEPLAY_GROUP = "GAMEPLAY", COMPLETION_LABEL = "Accurate Completion";
    private const string DLC_LABEL = "Luminous Suits DLC", AUTO_DLC = "Auto", LINKED_DLC = "Linked";
    private const string HUB_LABEL = "Faster Hub Movement", STAGE_LABEL = "Faster Stage Movement";
    private const string KNUCKLES_LABEL = "Knuckles Jump Fix";
    private const string KNUCKLES_HINT = "Keep Knuckles' rising attack through pauses to prevent infinite jumps.";
    private const string HUB_HINT = "Increase the running speed of player-controlled heroes in hubs.";
    private const string STAGE_HINT = "Run faster in stages. Scripted chases keep their original speed.";
    private const string PREPARE_FIX = "Return to Games and prepare Rise of Lyric again to enable this fix.";
    private const string DLC_HINT = "Select the US DLC folder. Auto checks the dlc folder or WUA.";
    private const string UNLINK_HINT = "Unlink this folder to use auto detection. Changes apply on the next launch.";
    private const string COMPLETION_HINT = "Show two decimals in File Select and Completion Tracker. Reach every goal for 100.00%.";
    private const string LINK_SCOPE = "LC + SC";
    private const string LINK_GROUP = "LOCAL LINK", LINK_MODE = "Wii U / Nintendo 3DS", LIVE = "Live", QUICK = "Quick";
    private const string LINK_HINT = "Live opens both games. Quick uses saved progress. F1 or L3 + R3 cancels a live link.";
    private const string MUTE_HINT = "Mute game audio when neither game window has focus.";
    private const string PAUSE_HINT = "Pause gameplay when neither game window has focus.";
    private const string IMPROVEMENT_RANGE = "{0} - {1}  /  {2}";
    private const string BACKGROUND_GROUP = "BACKGROUND", GRAPHICS_GROUP = "GRAPHICS";
    private const string GLOBAL_SCOPE = "ALL GAMES", TITLE_SCOPE = "THIS GAME";
    private const int LIST_TOP = 218, LIST_BOTTOM = 575, GROUP_STEP = 34, OPTION_STEP = 50, OPTION_H = 44;
    private const int LIST_WIDTH = 915, LIST_INSET = 21, LIST_LABEL_W = 590, LIST_VALUE_W = 240;
    private const int LIST_VALUE_X = 1076, SCOPE_X = 1132, RANGE_X = 1150, RANGE_Y = 181, RANGE_W = 164;
    private const int ITEM_PAD = 9, GROUP_PAD = 6, GROUP_SIZE = 16, GROUP_W = 260;
    private const int TRACK_W = 7, TRACK_X = GUIDE_X + GUIDE_WIDTH - TRACK_W, TRACK_H = LIST_BOTTOM - LIST_TOP;

    private static string _ExtraAction(ExtraPages extra)
    {
        const string select = "Select", unlink = "Unlink";
        if (extra.CanClear) return CLEAR_AWARDS;

        if (extra.CanRestore) return RESTORE_LABEL;

        if (extra.Item == Improvement.AddOn) return extra.AddOn ? unlink : select;

        return extra.Item is Improvement.Interpolation or Improvement.Scale or Improvement.HubRun or Improvement.StageRun
            ? CYCLE_VALUE : TOGGLE_LABEL;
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
        Improvement.Completion or Improvement.HubRun or Improvement.StageRun or Improvement.AddOn or Improvement.KnucklesFix => GAMEPLAY_GROUP,
        Improvement.Link => LINK_GROUP,
        Improvement.Mute or Improvement.Pause => BACKGROUND_GROUP,
        _ => GRAPHICS_GROUP
    };

    private string _GraphicsNote(MenuAction action) => action switch
    {
        MenuAction.Aspect or MenuAction.Interpolation when InGame => ON_RESUME,
        _ when InGame => NEXT_START,
        MenuAction.TvScale => TV_NOTE,
        MenuAction.ShadowScale => SHADOW_NOTE,
        MenuAction.Aspect => WIDE_NOTE,
        MenuAction.Interpolation => RATE_NOTE,
        _ => RENDER_NOTE
    };

    private string _ImprovementHint(Improvement item) => item switch
    {
        Improvement.HubRun when Extras?.Locked(item) == true => STORY_TASK,
        Improvement.StageRun when Extras?.Locked(item) == true => FULL_TASK,
        Improvement.AddOn => Extras?.AddOn == true ? UNLINK_HINT : DLC_HINT,
        Improvement.KnucklesFix when NeedsBuild[LYRIC_INDEX] => PREPARE_FIX,
        Improvement.HubRun or Improvement.StageRun or Improvement.KnucklesFix when InGame => ON_RESUME,
        Improvement.HubRun => HUB_HINT,
        Improvement.StageRun => STAGE_HINT,
        Improvement.KnucklesFix => KNUCKLES_HINT,
        Improvement.Completion => COMPLETION_HINT,
        Improvement.Link => LINK_HINT,
        Improvement.Mute => MUTE_HINT,
        Improvement.Pause => PAUSE_HINT,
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
        if (Extras is not { Current: ExtraSection.Improvement, CanScroll: true } page || !_InList(x, y) || lines == ORIGIN) return false;

        page.Scroll(lines);
        return true;
    }

    private static SDL_Scancode _ClickImprovement(ExtraPages page, float x, float y)
    {
        if (!_InList(x, y)) return SDL_SCANCODE_UNKNOWN;

        if (x >= GUIDE_X + LIST_WIDTH)
        {
            if (!page.CanScroll) return SDL_SCANCODE_UNKNOWN;

            int target = (int)Math.Round((y - LIST_TOP) / TRACK_H * page.Items.Length - ExtraPages.VISIBLE_ROWS / (float)HALVES);
            page.Scroll(target - page.ScrollTop);
            return SDL_SCANCODE_UNKNOWN;
        }

        int row = Enumerable.Range(page.ScrollTop, page.VisibleOffsets.Length)
            .FirstOrDefault(i => y - _OptionTop(page, i) is >= ORIGIN and < OPTION_H, -STEP);
        if (row < ORIGIN) return SDL_SCANCODE_UNKNOWN;

        page.SelectRow(row);
        return SDL_SCANCODE_RETURN;
    }

    private void _DrawScrollBar(ExtraPages page, uint accent)
    {
        string range = string.Format(IMPROVEMENT_RANGE, page.ScrollTop + STEP, page.ScrollTop + ExtraPages.VISIBLE_ROWS, page.Items.Length);
        _Text(RANGE_X, RANGE_Y, SECTION_SIZE, range, QUIET, RANGE_W, Face.ExtraBold);
        _Box(TRACK_X, LIST_TOP, TRACK_W, TRACK_H, QUIET, MUTED_ALPHA);
        float unit = TRACK_H / (float)page.Items.Length;
        _Box(TRACK_X, LIST_TOP + unit * page.ScrollTop, TRACK_W, unit * ExtraPages.VISIBLE_ROWS, accent);
    }

    private static string _ToggleState(bool enabled) => enabled ? MOD_ON : MOD_OFF;

    private void _DrawImprovements(ExtraPages page, uint accent, int scale)
    {
        if (page.CanScroll) _DrawScrollBar(page, accent);
        Array.ForEach(page.VisibleOffsets, offset =>
        {
            int index = page.ScrollTop + offset;
            int y = _OptionTop(page, index);
            var item = page.Items[index];
            _ImprovementHeader(page, index, y, accent);

            var (label, value) = item switch
            {
                Improvement.AddOn => (DLC_LABEL, page.AddOn ? LINKED_DLC : AUTO_DLC),
                Improvement.HubRun => (HUB_LABEL, page.FasterHub.Label()),
                Improvement.StageRun => (STAGE_LABEL, page.FasterStage.Label()),
                Improvement.KnucklesFix => (KNUCKLES_LABEL, _ToggleState(page.KnucklesFix)),
                Improvement.Completion => (COMPLETION_LABEL, _ToggleState(page.Accurate)),
                Improvement.Link => (LINK_MODE, page.Quick ? QUICK : LIVE),
                Improvement.Mute => (MUTE_BACKGROUND, _ToggleState(page.Muted)),
                Improvement.Pause => (PAUSE_BACKGROUND, _ToggleState(page.Paused)),
                _ => _GraphicsValue(_GraphicsAction(item), scale)
            };
            if (page.Locked(item)) _LockedSpeed(y, label, item, page.Row == index);
            else _ImprovementRow(y, label, value, accent, page.Row == index);
        });
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, page.Message ?? _ImprovementHint(page.Item),
            page.Message == null ? QUIET : accent, GUIDE_WIDTH, alignLeft: true);
    }

    private static string _Scope(string group) => group switch
    {
        LINK_GROUP => LINK_SCOPE,
        BACKGROUND_GROUP => GLOBAL_SCOPE,
        _ => TITLE_SCOPE
    };

    private void _ImprovementHeader(ExtraPages page, int index, int y, uint accent)
    {
        string group = _Group(page.Items[index]);
        if (index != page.ScrollTop && _Group(page.Items[index - STEP]) == group) return;

        int header = y - GROUP_STEP + GROUP_PAD;
        _Text(GUIDE_X, header, GROUP_SIZE, group, accent, GROUP_W, Face.ExtraBold, true);
        _Text(SCOPE_X, header, HEAD_SIZE, _Scope(group), QUIET, RANGE_W, Face.ExtraBold);
    }

    private void _LockedSpeed(int y, string label, Improvement item, bool active)
    {
        const int lockX = GUIDE_X + 342, body = 16, half = 8, loop = 10, radius = 5, weight = 2;
        const int title = lockX + 28, nameWidth = 305, titleWidth = GUIDE_X + LIST_WIDTH - title - LIST_INSET;
        const int inset = 12, mid = OPTION_H / HALVES, height = 12;
        const uint dim = 0xb2b4b4, focused = 0x474949, idle = 0x282a2a;
        const string required = "Complete \"{0}\"";
        uint color = active ? WHITE : dim;
        _Box(GUIDE_X, y, LIST_WIDTH, OPTION_H, active ? focused : idle, PANEL_ALPHA);
        if (active) _Box(GUIDE_X, y, SECTION_GAP, OPTION_H, WHITE);
        _Text(GUIDE_X + LIST_INSET, y + ITEM_PAD, HISTORY_SIZE, label, color, nameWidth, Face.ExtraBold, true);
        _Plate(lockX - radius, y + mid - loop, loop, height, color, color, radius: radius);
        _Plate(lockX - radius + weight, y + mid - loop + weight, loop - weight * HALVES, loop, INK, INK, radius: radius);
        _Box(lockX - half, y + mid - weight, body, height, color);
        string name = item == Improvement.HubRun ? SYNERGY_TITLE : HEROES_TITLE;
        _Text(title, y + inset, GROUP_SIZE, string.Format(required, name), color, titleWidth, Face.SemiBold, true);
    }

    private void _ImprovementRow(int y, string label, string value, uint accent, bool active)
    {
        uint ink = active ? INK : WHITE;
        _Box(GUIDE_X, y, LIST_WIDTH, OPTION_H, active ? PAPER : INK, PANEL_ALPHA);
        if (active) _Box(GUIDE_X, y, SECTION_GAP, OPTION_H, accent);
        _Text(GUIDE_X + LIST_INSET, y + ITEM_PAD, HISTORY_SIZE, label, ink,
            LIST_LABEL_W, Face.ExtraBold, true);
        _Text(LIST_VALUE_X, y + ITEM_PAD, HISTORY_SIZE, value, ink, LIST_VALUE_W, Face.ExtraBold);
    }
}
