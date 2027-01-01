using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string ACHIEVEMENTS_LABEL = "Achievements", CONSTRUCTION_LABEL = "UNDER CONSTRUCTION";
    private const int SIGN_Y = 308, SIGN_HEIGHT = 176, SIGN_TITLE_Y = 375, SIGN_SIZE = 36;
    private const int STRIPE_WIDTH = 14, STRIPE_GAP = 11, STRIPE_HEIGHT = 10, STRIPE_COUNT = 7, STRIPE_LEAN = -7;
    private const int STRIPE_TOP = 340, STRIPE_BOTTOM = 443;

    private const string CLEAR_AWARDS = "Clear", CLEAR_TITLE = "Clear achievements?";
    private const string CLEAR_SCOPE = "Reset Rise of Lyric achievements and counters? Saves and backups stay intact.";
    private const string CLEAR_WARNING = "Goals met by existing saves will unlock again.";
    private const string AWARD_NOTE = "Use Up and Down to browse. Secrets are optional and do not count toward the main set.";
    private const string AWARD_NEXT = "Next group", AWARD_COUNT = "{0}/{1}";
    private const string AWARD_TOTAL = "{0} / {1} UNLOCKED", CLEAR_LIST = "Clear achievements";
    private const string AWARD_LOCKED = "LOCKED", AWARD_EARNED = "UNLOCKED", AWARD_REWARD = "Reward   /   ";
    private const int AWARD_GROUP_WIDTH = 218, AWARD_GROUP_STEP = 60, AWARD_GROUP_HEIGHT = AWARD_GROUP_STEP - SECTION_GAP;
    private const int AWARD_GROUP_PAD = 15, AWARD_GROUP_NAME = 130, AWARD_GROUP_SUM = 55, AWARD_GROUP_CENTER = GUIDE_X + 181;
    private const int AWARD_TOP = LIST_TOP, AWARD_STEP = 90, AWARD_HEIGHT = AWARD_STEP - SECTION_GAP;
    private const int AWARD_LEFT = GUIDE_X + AWARD_GROUP_WIDTH + 12, AWARD_WIDTH = TRACK_X - AWARD_LEFT - 12;
    private const int AWARD_TEXT = AWARD_LEFT + 16, AWARD_BODY = AWARD_WIDTH - 32, AWARD_TITLE = AWARD_BODY - 116;
    private const int AWARD_STATUS = AWARD_LEFT + AWARD_WIDTH - 66, AWARD_NAME_Y = 6, AWARD_STATUS_OFFSET = 5;
    private const int AWARD_TASK_Y = 32, AWARD_DETAIL_Y = 56, AWARD_SIMPLE_NAME_Y = 15, AWARD_SIMPLE_TASK_Y = 44;
    private const int AWARD_SUM_X = 1103, AWARD_BADGE_X = 928, AWARD_BADGE_Y = 190;
    private const int HUB_AWARD = LyricAchievement.STORY, STAGE_AWARD = LyricAchievement.COMPLETE;
    private static readonly int[] AWARD_OFFSETS = Enumerable.Range(ORIGIN, ExtraPages.AWARD_ROWS).ToArray();

    private const int CUP_RIM = 18, CUP_TOP = 23, CUP_BOWL = 20, CUP_ROUND = 6, CUP_TIP = 8, CUP_BASE_Y = 19;
    private const int CUP_FOOT = 15, CUP_WEIGHT = 5, CUP_HANDLE = 28, CUP_FLARE = 11, CUP_DIP = 10;
    private const int SIGN_CENTER = GUIDE_X + GUIDE_WIDTH / HALVES, STRIPE_PITCH = STRIPE_WIDTH + STRIPE_GAP;
    private const int STRIPE_START = SIGN_CENTER - (STRIPE_COUNT * STRIPE_PITCH - STRIPE_GAP) / HALVES;
    private static readonly int[] STRIPES = Enumerable.Range(ORIGIN, STRIPE_COUNT).ToArray();

    private void _DrawAchievements(ExtraPages page, uint accent)
    {
        if (page.Record is not { } record)
        {
            _Construction(accent);
            return;
        }

        _Cup(AWARD_BADGE_X, AWARD_BADGE_Y, accent);
        _Text(AWARD_SUM_X, SUBTITLE_Y, HEADING_SIZE, string.Format(AWARD_TOTAL, record.Count, LyricAchievement.All.Length),
            accent, GROUP_W, Face.BlackItalic);
        int top = AWARD_TOP;
        Array.ForEach(page.AwardGroups, group =>
        {
            bool active = page.Row >= group.Start && page.Row < group.Start + group.Length;
            _Box(GUIDE_X, top, AWARD_GROUP_WIDTH, AWARD_GROUP_HEIGHT, active ? accent : INK, PANEL_ALPHA);
            _Text(GUIDE_X + AWARD_GROUP_PAD, top + AWARD_GROUP_PAD, SECTION_SIZE, group.Name, active ? INK : WHITE,
                AWARD_GROUP_NAME, Face.ExtraBold, true);
            _Text(AWARD_GROUP_CENTER, top + AWARD_GROUP_PAD, SECTION_SIZE, string.Format(AWARD_COUNT, group.Earned, group.Length),
                active ? INK : accent, AWARD_GROUP_SUM, Face.ExtraBold);
            top += AWARD_GROUP_STEP;
        });
        if (page.HasAwards)
        {
            _Box(GUIDE_X, top, AWARD_GROUP_WIDTH, AWARD_GROUP_HEIGHT, page.CanClear ? PAPER : INK, PANEL_ALPHA);
            _Text(GUIDE_X + AWARD_GROUP_WIDTH / HALVES, top + AWARD_GROUP_PAD, SECTION_SIZE,
                CLEAR_LIST, page.CanClear ? INK : QUIET, AWARD_GROUP_WIDTH, Face.ExtraBold);
        }

        Array.ForEach(AWARD_OFFSETS, offset => _AwardRow(page, offset, record, accent));
        var shown = page.ActiveGroup;
        var step = TRACK_H / (float)shown.Length;
        _Box(TRACK_X, LIST_TOP, TRACK_W, TRACK_H, QUIET, MUTED_ALPHA);
        _Box(TRACK_X, LIST_TOP + (page.ScrollTop - shown.Start) * step, TRACK_W, step * ExtraPages.AWARD_ROWS, accent);
        var note = page.Message ?? (page.CanClear ? CLEAR_SCOPE : AWARD_NOTE);
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, note, page.Message == null ? QUIET : accent, GUIDE_WIDTH, alignLeft: true);
    }

    private void _AwardRow(ExtraPages page, int offset, LyricRecord record, uint accent)
    {
        int index = page.ScrollTop + offset;
        int top = AWARD_TOP + offset * AWARD_STEP;
        var item = LyricAchievement.All[index];
        bool earned = record.Has(item.Id), active = page.Row == index;
        var detail = item.Id switch
        {
            HUB_AWARD => AWARD_REWARD + MovementReward.HUB.Label,
            STAGE_AWARD => AWARD_REWARD + MovementReward.STAGE.Label,
            _ => page.AwardDetails[index]
        };
        bool simple = detail.Length == ORIGIN;
        int nameY = top + (simple ? AWARD_SIMPLE_NAME_Y : AWARD_NAME_Y);
        uint ink = active ? INK : WHITE;
        _Box(AWARD_LEFT, top, AWARD_WIDTH, AWARD_HEIGHT, active ? PAPER : INK, PANEL_ALPHA);
        _Box(AWARD_LEFT, top, SECTION_GAP, AWARD_HEIGHT, earned ? accent : QUIET);
        _Text(AWARD_TEXT, nameY, HISTORY_SIZE, item.Title, ink, AWARD_TITLE, Face.BlackItalic, true);
        uint status = earned ? accent : QUIET;
        _Text(AWARD_STATUS, nameY + AWARD_STATUS_OFFSET, HEAD_SIZE, earned ? AWARD_EARNED : AWARD_LOCKED,
            active ? INK : status, AWARD_BODY - AWARD_TITLE, Face.ExtraBold);
        _Text(AWARD_TEXT, top + (simple ? AWARD_SIMPLE_TASK_Y : AWARD_TASK_Y), SECTION_SIZE,
            item.Task, active ? INK : QUIET, AWARD_BODY, Face.SemiBold, true);
        _Text(AWARD_TEXT, top + AWARD_DETAIL_Y, GROUP_SIZE, detail, active ? INK : accent, AWARD_BODY, Face.ExtraBold, true);
    }

    private static SDL_Scancode _ClickAchievement(ExtraPages page, float x, float y)
    {
        if (!page.Browsing || !_InList(x, y)) return SDL_SCANCODE_UNKNOWN;

        if (x < GUIDE_X + AWARD_GROUP_WIDTH)
        {
            var group = (int)(y - AWARD_TOP) / AWARD_GROUP_STEP;
            if ((y - AWARD_TOP) % AWARD_GROUP_STEP >= AWARD_GROUP_HEIGHT) return SDL_SCANCODE_UNKNOWN;

            if (group < page.AwardGroups.Length) page.SelectRow(page.AwardGroups[group].Start);
            else if (page.HasAwards)
            {
                page.SelectRow(LyricAchievement.All.Length);
                return SDL_SCANCODE_RETURN;
            }

            return SDL_SCANCODE_UNKNOWN;
        }

        if (x >= AWARD_LEFT + AWARD_WIDTH)
        {
            var group = page.ActiveGroup;
            var row = (int)((y - AWARD_TOP) / TRACK_H * group.Length);
            page.SelectRow(group.Start + row);
        }
        else if (x >= AWARD_LEFT && (y - AWARD_TOP) % AWARD_STEP < AWARD_HEIGHT)
            page.SelectRow(page.ScrollTop + (int)(y - AWARD_TOP) / AWARD_STEP);

        return SDL_SCANCODE_UNKNOWN;
    }

    private void _Cup(int x, int y, uint color)
    {
        Array.ForEach(CORNERS, side =>
        {
            var outer = x + side * CUP_HANDLE;
            var inner = x + side * CUP_FLARE;
            _Stroke(inner, y - CUP_RIM, outer, y - CUP_RIM, CUP_WEIGHT, color);
            _Stroke(outer, y - CUP_RIM, outer, y - CUP_DIP, CUP_WEIGHT, color);
            _Stroke(outer, y - CUP_DIP, inner, y, CUP_WEIGHT, color);
        });
        _Plate(x - CUP_RIM, y - CUP_TOP, CUP_RIM * HALVES, CUP_BOWL, color, color, radius: CUP_ROUND);
        _Triangle(color, x - CUP_RIM, y - CUP_DIP, x + CUP_RIM, y - CUP_DIP, x, y + CUP_TIP);
        _Stroke(x, y, x, y + CUP_BASE_Y, CUP_WEIGHT, color);
        _Stroke(x - CUP_FOOT, y + CUP_BASE_Y, x + CUP_FOOT, y + CUP_BASE_Y, CUP_WEIGHT, color);
    }

    private void _Construction(uint accent)
    {
        _Box(GUIDE_X, SIGN_Y, GUIDE_WIDTH, SIGN_HEIGHT, INK, PANEL_ALPHA);
        Array.ForEach(STRIPES, i =>
        {
            var x = STRIPE_START + STRIPE_PITCH * i;
            _Plate(x, STRIPE_TOP, STRIPE_WIDTH, STRIPE_HEIGHT, accent, accent, STRIPE_LEAN);
            _Plate(x, STRIPE_BOTTOM, STRIPE_WIDTH, STRIPE_HEIGHT, accent, accent, STRIPE_LEAN);
        });
        _Text(SIGN_CENTER, SIGN_TITLE_Y, SIGN_SIZE, CONSTRUCTION_LABEL, PAPER, GUIDE_WIDTH, Face.BlackItalic);
    }
}
