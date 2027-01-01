using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string IMPROVEMENT_LABEL = "Improvement", TOGGLE_LABEL = "Toggle", CYCLE_VALUE = "Change";
    private const string MUSIC_GROUP = "MUSIC", MUSIC_MODE = "Lower music", MUSIC_AMOUNT = "Reduce by";
    private const string MUSIC_HINT = "Choose when to lower music. Dialogue and sound effects keep their volume.";
    private const string AMOUNT_HINT = "Reduce music by this amount when the selected condition applies.";
    private const string TALKING = "Dialogue", AWAY = "Background", EITHER = "Dialogue or background", ALWAYS = "Always";
    private const string QUARTER = "25%", HALF_MUSIC = "50%", MOST = "75%", ALL_MUSIC = "100%";
    private const string MUTE_BACKGROUND = "Mute in background", PAUSE_BACKGROUND = "Pause in background";
    private const string GAMEPLAY_GROUP = "GAMEPLAY", COMPLETION_LABEL = "Accurate Completion";
    private const string LANGUAGE_LABEL = "Game Language";
    private const string LANGUAGE_HINT = "Changes game text and voices on the next launch. Voice mods can replace the audio.";
    private const string DLC_LABEL = "Luminous Suits DLC", AUTO_DLC = "Auto", LINKED_DLC = "Linked";
    private const string NATIVE_60_LABEL = "Native 60 FPS (Experimental)";
    private const string NATIVE_60_HINT = "Solo only. Pauses interpolation and may affect game timing.";
    private const string NATIVE_60_RESUME = "Solo only. Pauses interpolation on resume. Timing may vary.";
    private const string PAUSED_RATE_HINT = "Turn off Native 60 FPS in Improvement to change interpolation.";
    private const string KNUCKLES_LABEL = "Knuckles Jump Fix";
    private const string KNUCKLES_HINT = "Keep Knuckles' rising attack through pauses to prevent infinite jumps.";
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

    private const string SELECT_DLC = "Select", UNLINK_DLC = "Unlink";
    private const int LOCK_X = GUIDE_X + 342, LOCK_BODY = 16, LOCK_HALF = LOCK_BODY / HALVES, LOCK_LOOP = 10;
    private const int LOCK_RADIUS = 5, LOCK_WEIGHT = 2, LOCK_INSET = 12, LOCK_HEIGHT = 12;
    private const int LOCK_TITLE = LOCK_X + 28, LOCK_NAME_WIDTH = 305, LOCK_MID = OPTION_H / HALVES;
    private const int LOCK_TITLE_WIDTH = GUIDE_X + LIST_WIDTH - LOCK_TITLE - LIST_INSET;
    private const uint LOCK_DIM = 0xb2b4b4, LOCK_FOCUSED = 0x474949, LOCK_IDLE = 0x282a2a;
    private const string LOCK_REQUIRED = "Complete \"{0}\"";

    private static string _ExtraAction(ExtraPages extra)
    {
        if (extra.Current == ExtraSection.Online) return CONFIRM_LABEL;

        if (extra.Browsing) return extra.CanClear ? CLEAR_AWARDS : AWARD_NEXT;

        if (extra.CanRestore) return RESTORE_LABEL;

        if (extra.Item == Improvement.AddOn) return extra.AddOn ? UNLINK_DLC : SELECT_DLC;

        return extra.Item is Improvement.Interpolation or Improvement.Scale or Improvement.HubRun
            or Improvement.StageRun or Improvement.Language
            or Improvement.Music or Improvement.Reduction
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
        Improvement.Completion or Improvement.HubRun or Improvement.StageRun or Improvement.Language
            or Improvement.AddOn or Improvement.KnucklesFix => GAMEPLAY_GROUP,
        Improvement.Link => LINK_GROUP,
        Improvement.Music or Improvement.Reduction => MUSIC_GROUP,
        Improvement.Mute or Improvement.Pause => BACKGROUND_GROUP,
        _ => GRAPHICS_GROUP
    };

    private string _GraphicsNote(MenuAction action) => action switch
    {
        MenuAction.Interpolation when Native60 => PAUSED_RATE_HINT,
        MenuAction.Aspect or MenuAction.Interpolation when InGame => ON_RESUME,
        _ when InGame => NEXT_START,
        MenuAction.TvScale => TV_NOTE,
        MenuAction.ShadowScale => SHADOW_NOTE,
        MenuAction.Aspect => WIDE_NOTE,
        MenuAction.Interpolation => RATE_NOTE,
        _ => RENDER_NOTE
    };

    private string _ImprovementHint(ExtraPages page)
    {
        if (MovementReward.For(page.Item) is { } reward)
        {
            if (reward.Locked(page.Awards)) return reward.Task;

            return InGame ? ON_RESUME : reward.Hint;
        }

        return page.Item switch
        {
            Improvement.Language => LANGUAGE_HINT,
            Improvement.AddOn => page.AddOn ? UNLINK_HINT : DLC_HINT,
            Improvement.Native60 => InGame ? NATIVE_60_RESUME : NATIVE_60_HINT,
            Improvement.KnucklesFix when NeedsBuild[LYRIC_INDEX] => PREPARE_FIX,
            Improvement.KnucklesFix => InGame ? ON_RESUME : KNUCKLES_HINT,
            Improvement.Completion => COMPLETION_HINT,
            Improvement.Link => LINK_HINT,
            Improvement.Music => MUSIC_HINT,
            Improvement.Reduction => AMOUNT_HINT,
            Improvement.Mute => MUTE_HINT,
            Improvement.Pause => PAUSE_HINT,
            _ => _GraphicsNote(_GraphicsAction(page.Item))
        };
    }

    private static int _OptionTop(ExtraPages page, int index)
    {
        if (index == page.ScrollTop) return LIST_TOP + GROUP_STEP;

        var previous = index - STEP;
        var gap = _Group(page.Items[previous]) == _Group(page.Items[index]) ? ORIGIN : GROUP_STEP;
        return _OptionTop(page, previous) + OPTION_STEP + gap;
    }

    private static bool _InList(float x, float y) =>
        x is >= GUIDE_X and < GUIDE_X + GUIDE_WIDTH && y is >= LIST_TOP and < LIST_BOTTOM;

    internal bool ScrollExtras(float x, float y, int lines)
    {
        if (Extras is not { Confirming: false } page || !_InList(x, y) || lines == ORIGIN) return false;

        if (!page.Browsing && page is not { Current: ExtraSection.Improvement, CanScroll: true }) return false;

        page.Scroll(lines);
        return true;
    }

    private static SDL_Scancode _ClickImprovement(ExtraPages page, float x, float y)
    {
        if (!_InList(x, y)) return SDL_SCANCODE_UNKNOWN;

        if (x >= GUIDE_X + LIST_WIDTH)
        {
            if (!page.CanScroll) return SDL_SCANCODE_UNKNOWN;

            var target = (int)Math.Round((y - LIST_TOP) / TRACK_H * page.Items.Length - ExtraPages.VISIBLE_ROWS / (float)HALVES);
            page.Scroll(target - page.ScrollTop);
            return SDL_SCANCODE_UNKNOWN;
        }

        var row = Enumerable.Range(page.ScrollTop, page.VisibleOffsets.Length)
            .FirstOrDefault(i => y - _OptionTop(page, i) is >= ORIGIN and < OPTION_H, -STEP);
        if (row < ORIGIN) return SDL_SCANCODE_UNKNOWN;

        page.SelectRow(row);
        return SDL_SCANCODE_RETURN;
    }

    private void _DrawScrollBar(ExtraPages page, uint accent)
    {
        var range = string.Format(IMPROVEMENT_RANGE, page.ScrollTop + STEP, page.ScrollTop + ExtraPages.VISIBLE_ROWS, page.Items.Length);
        _Text(RANGE_X, RANGE_Y, SECTION_SIZE, range, QUIET, RANGE_W, Face.ExtraBold);
        _Box(TRACK_X, LIST_TOP, TRACK_W, TRACK_H, QUIET, MUTED_ALPHA);
        var unit = TRACK_H / (float)page.Items.Length;
        _Box(TRACK_X, LIST_TOP + unit * page.ScrollTop, TRACK_W, unit * ExtraPages.VISIBLE_ROWS, accent);
    }

    private static string _ToggleState(bool enabled) => enabled ? MOD_ON : MOD_OFF;

    private (string Label, string Value) _ImprovementValue(ExtraPages page, Improvement item, int scale) => item switch
    {
        Improvement.Language => (LANGUAGE_LABEL, page.Values.Language.ToString()),
        Improvement.AddOn => (DLC_LABEL, page.AddOn ? LINKED_DLC : AUTO_DLC),
        Improvement.HubRun => (MovementReward.HUB.Label, page.Values.FasterHub.Label()),
        Improvement.StageRun => (MovementReward.STAGE.Label, page.Values.FasterStage.Label()),
        Improvement.Native60 => (NATIVE_60_LABEL, _ToggleState(page.Values.Native60)),
        Improvement.KnucklesFix => (KNUCKLES_LABEL, _ToggleState(page.Values.KnucklesFix)),
        Improvement.Completion => (COMPLETION_LABEL, _ToggleState(page.Values.Accurate)),
        Improvement.Link => (LINK_MODE, page.Values.Quick ? QUICK : LIVE),
        Improvement.Music => (MUSIC_MODE, page.Values.Music.Mode switch
        {
            MusicMode.Dialogue => TALKING,
            MusicMode.Background => AWAY,
            MusicMode.Both => EITHER,
            MusicMode.Always => ALWAYS,
            _ => MOD_OFF
        }),
        Improvement.Reduction => (MUSIC_AMOUNT, page.Values.Music.Reduction switch
        {
            MusicReduction.Quarter => QUARTER,
            MusicReduction.ThreeQuarters => MOST,
            MusicReduction.Full => ALL_MUSIC,
            _ => HALF_MUSIC
        }),
        Improvement.Mute => (MUTE_BACKGROUND, _ToggleState(page.Values.Muted)),
        Improvement.Pause => (PAUSE_BACKGROUND, _ToggleState(page.Values.Paused)),
        _ => _GraphicsValue(_GraphicsAction(item), scale)
    };

    private void _DrawImprovements(ExtraPages page, uint accent, int scale)
    {
        if (page.CanScroll) _DrawScrollBar(page, accent);
        Array.ForEach(page.VisibleOffsets, offset =>
        {
            var index = page.ScrollTop + offset;
            var y = _OptionTop(page, index);
            var item = page.Items[index];
            _ImprovementHeader(page, index, y, accent);

            if (MovementReward.For(item) is { } reward && reward.Locked(page.Awards))
            {
                _LockedSpeed(y, reward, page.Row == index);
                return;
            }

            var (label, value) = _ImprovementValue(page, item, scale);
            _ImprovementRow(y, label, value, accent, page.Row == index);
        });
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, page.Message ?? _ImprovementHint(page),
            page.Message == null ? QUIET : accent, GUIDE_WIDTH, alignLeft: true);
    }

    private static string _Scope(string group) => group switch
    {
        LINK_GROUP => LINK_SCOPE,
        BACKGROUND_GROUP or MUSIC_GROUP => GLOBAL_SCOPE,
        _ => TITLE_SCOPE
    };

    private void _ImprovementHeader(ExtraPages page, int index, int y, uint accent)
    {
        var group = _Group(page.Items[index]);
        if (index != page.ScrollTop && _Group(page.Items[index - STEP]) == group) return;

        var header = y - GROUP_STEP + GROUP_PAD;
        _Text(GUIDE_X, header, GROUP_SIZE, group, accent, GROUP_W, Face.ExtraBold, true);
        _Text(SCOPE_X, header, HEAD_SIZE, _Scope(group), QUIET, RANGE_W, Face.ExtraBold);
    }

    private void _LockedSpeed(int y, MovementReward reward, bool active)
    {
        var color = active ? WHITE : LOCK_DIM;
        _Box(GUIDE_X, y, LIST_WIDTH, OPTION_H, active ? LOCK_FOCUSED : LOCK_IDLE, PANEL_ALPHA);
        if (active) _Box(GUIDE_X, y, SECTION_GAP, OPTION_H, WHITE);
        _Text(GUIDE_X + LIST_INSET, y + ITEM_PAD, HISTORY_SIZE, reward.Label, color, LOCK_NAME_WIDTH, Face.ExtraBold, true);
        _Plate(LOCK_X - LOCK_RADIUS, y + LOCK_MID - LOCK_LOOP, LOCK_LOOP, LOCK_HEIGHT, color, color, radius: LOCK_RADIUS);
        _Plate(LOCK_X - LOCK_RADIUS + LOCK_WEIGHT, y + LOCK_MID - LOCK_LOOP + LOCK_WEIGHT, LOCK_LOOP - LOCK_WEIGHT * HALVES, LOCK_LOOP, INK, INK, radius: LOCK_RADIUS);
        _Box(LOCK_X - LOCK_HALF, y + LOCK_MID - LOCK_WEIGHT, LOCK_BODY, LOCK_HEIGHT, color);
        _Text(LOCK_TITLE, y + LOCK_INSET, GROUP_SIZE, string.Format(LOCK_REQUIRED, reward.Title), color, LOCK_TITLE_WIDTH, Face.SemiBold, true);
    }

    private void _ImprovementRow(int y, string label, string value, uint accent, bool active)
    {
        var ink = active ? INK : WHITE;
        _Box(GUIDE_X, y, LIST_WIDTH, OPTION_H, active ? PAPER : INK, PANEL_ALPHA);
        if (active) _Box(GUIDE_X, y, SECTION_GAP, OPTION_H, accent);
        _Text(GUIDE_X + LIST_INSET, y + ITEM_PAD, HISTORY_SIZE, label, ink,
            LIST_LABEL_W, Face.ExtraBold, true);
        _Text(LIST_VALUE_X, y + ITEM_PAD, HISTORY_SIZE, value, ink, LIST_VALUE_W, Face.ExtraBold);
    }
}
