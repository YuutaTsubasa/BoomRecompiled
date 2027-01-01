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
    private const string CLEAR_CRYSTAL = "Reset Shattered Crystal achievements? Saves and backups stay intact.";
    private const string CLEAR_WARNING = "Goals met by existing saves will unlock again.";
    private const string AWARD_NEXT = "Next group", AWARD_COUNT = "{0}/{1}", AWARD_ID = "#{0:00}";
    private const string AWARD_TOTAL = "{0} / {1} UNLOCKED", CLEAR_LIST = "Clear achievements";
    private const string AWARD_LOCKED = "LOCKED", AWARD_EARNED = "UNLOCKED";
    private const string AWARD_OPTIONAL = "Optional";
    private const int TRAIL_Y = NOTE_TOP + 10, TRAIL_PAD = 22, TRAIL_R = 11, TRAIL_SMALL = 7, TRAIL_HOLE = 4;
    private const int TRAIL_WEIGHT = 3, TRAIL_TIP = 17, TRAIL_HEAD = 24, TRAIL_ARROW = 8;
    private const string AWARD_ORIGIN = "{0}     /     {1}";
    private const int AWARD_GROUP_WIDTH = 201, AWARD_GROUP_STEP = 60, AWARD_GROUP_HEIGHT = 51;
    private const int AWARD_GROUP_PAD = 12, AWARD_GROUP_NAME = 126, AWARD_GROUP_SUM = 45;
    private const int AWARD_GROUP_CENTER = GUIDE_X + 167, AWARD_GROUP_METER = 43, AWARD_GROUP_INSET = 11;
    private const int AWARD_GROUP_SLANT = -7, AWARD_GROUP_GAP = 6, AWARD_GROUP_LINE = 4;
    private const int AWARD_TOP = LIST_TOP, AWARD_STEP = 59, AWARD_HEIGHT = 51, FEATURE_HEIGHT = 180;
    private const int AWARD_LEFT = GUIDE_X + AWARD_GROUP_WIDTH + 19, AWARD_WIDTH = TRACK_X - AWARD_LEFT - 12;
    private const int AWARD_END = AWARD_LEFT + AWARD_WIDTH, AWARD_TEXT = AWARD_LEFT + 101, AWARD_TITLE = AWARD_WIDTH - 164;
    private const int AWARD_SUM_X = 1111, AWARD_BADGE_X = 950, AWARD_BADGE_Y = 190;
    private const int AWARD_ICON = AWARD_LEFT + 31, AWARD_NUM = AWARD_LEFT + 74, AWARD_NUM_W = 40;
    private const float CRYSTAL_NUMBER_DROP = 1.5f;
    private const int AWARD_CENTER = AWARD_HEIGHT / HALVES, AWARD_STATUS_X = AWARD_END - 27;
    private const uint AWARD_BG = 0x202c32, AWARD_COLLECTED = 0x243239, AWARD_MUTED = 0xafbdc3;
    private const uint AWARD_INACTIVE = 0x172024, AWARD_SELECTED = 0xffca50, AWARD_EDGE = 0x415157;
    private const int AWARD_SUM_W = 235, AWARD_BARS_X = 714, AWARD_BARS_Y = 182, AWARD_BAR_STEP = 13;
    private const int AWARD_BAR_WIDTH = 10, AWARD_BAR_HEIGHT = 14, AWARD_TICKS = 15, AWARD_TILT = -4;
    private static readonly int[] AWARD_OFFSETS = Enumerable.Range(ORIGIN, ExtraPages.AWARD_ROWS).ToArray();
    private static readonly int[] AWARD_BARS = Enumerable.Range(ORIGIN, AWARD_TICKS).ToArray();

    private const int CUP_RIM = 18, CUP_TOP = 23, CUP_BOWL = 20, CUP_ROUND = 6, CUP_TIP = 8, CUP_BASE_Y = 19;
    private const int CUP_FOOT = 15, CUP_WEIGHT = 5, CUP_HANDLE = 29, CUP_FLARE = 15, CUP_DIP = 10;
    private const int CUP_GRIP = 20, CUP_BEND = 14, CUP_ELBOW = 26, CUP_JOIN = 6, CUP_LINE = 4;
    private const int SIGN_CENTER = GUIDE_X + GUIDE_WIDTH / HALVES, STRIPE_PITCH = STRIPE_WIDTH + STRIPE_GAP;
    private const int STRIPE_START = SIGN_CENTER - (STRIPE_COUNT * STRIPE_PITCH - STRIPE_GAP) / HALVES;
    private static readonly int[] STRIPES = Enumerable.Range(ORIGIN, STRIPE_COUNT).ToArray();

    private const uint CRYSTAL_ROW = 0x27335a, CRYSTAL_BACK = 0x111931, CRYSTAL_WON = 0x343565;
    private const uint CRYSTAL_LABEL = 0xb8c9ed, CRYSTAL_TAB = 0x99f6ea;
    private uint _awardFace => _crystalMenu ? CRYSTAL_ROW : AWARD_BG;
    private uint _awardBase => _crystalMenu ? CRYSTAL_BACK : AWARD_INACTIVE;
    private uint _awardWon => _crystalMenu ? CRYSTAL_WON : AWARD_COLLECTED;
    private uint _awardActive => _crystalMenu ? CRYSTAL_TAB : AWARD_SELECTED;
    private uint _awardHighlight => _crystalMenu ? CRYSTAL_LIGHT : SUN;
    private uint _awardShadow => _crystalMenu ? CRYSTAL_SHADE : BRONZE;
    private uint _awardStripe => _crystalMenu ? CRYSTAL_COLOR : GOLD;
    private static string _ClearScope(ExtraPages page) => page.Crystal ? CLEAR_CRYSTAL : CLEAR_SCOPE;

    private void _DrawAchievements(ExtraPages page, uint accent)
    {
        if (!page.Browsing)
        {
            _Construction(accent);
            return;
        }

        _AwardScore(page, accent);
        _AwardCategories(page, accent);
        Array.ForEach(AWARD_OFFSETS, offset => _AwardRow(page, offset));
        var shown = page.ActiveGroup;
        var step = TRACK_H / (float)shown.Length;
        _Box(TRACK_X, LIST_TOP, TRACK_W, TRACK_H, AWARD_EDGE);
        _Box(TRACK_X, LIST_TOP + (page.ScrollTop - shown.Start) * step, TRACK_W, step * ExtraPages.AWARD_ROWS, accent);
        _AwardCaption(page, accent);
    }

    private void _AwardScore(ExtraPages page, uint accent)
    {
        float filled = page.EarnedCount * AWARD_TICKS / (float)page.Catalog.Length;
        Array.ForEach(AWARD_BARS, i =>
        {
            int x = AWARD_BARS_X + i * AWARD_BAR_STEP;
            _Plate(x, AWARD_BARS_Y, AWARD_BAR_WIDTH, AWARD_BAR_HEIGHT, AWARD_EDGE, AWARD_EDGE, AWARD_TILT);
            if (i < filled) _Plate(x, AWARD_BARS_Y, Math.Min(filled - i, STEP) * AWARD_BAR_WIDTH,
                AWARD_BAR_HEIGHT, _awardHighlight, accent, AWARD_TILT);
        });
        _Cup(AWARD_BADGE_X, AWARD_BADGE_Y, accent);
        _Text(AWARD_SUM_X, SUBTITLE_Y + STEP, HEADING_SIZE, string.Format(AWARD_TOTAL, page.EarnedCount, page.Catalog.Length),
            WHITE, AWARD_SUM_W, Face.BlackItalic);
    }

    private void _AwardCategories(ExtraPages page, uint accent)
    {
        int top = AWARD_TOP;
        float scale = page.AwardGroups.Min(group => _AwardScale(group.Name, HISTORY_SIZE, AWARD_GROUP_NAME));
        Array.ForEach(page.AwardGroups, group =>
        {
            bool active = page.Row >= group.Start && page.Row < group.Start + group.Length;
            int x = GUIDE_X + AWARD_GROUP_GAP;
            if (active) _Brush(x, top, AWARD_GROUP_WIDTH, AWARD_GROUP_HEIGHT, _awardActive);
            else _Plate(x, top, AWARD_GROUP_WIDTH, AWARD_GROUP_HEIGHT,
                _awardFace, _awardBase, AWARD_GROUP_SLANT);

            int start = GUIDE_X + AWARD_GROUP_INSET;
            _AwardHeading(start, top + AWARD_GROUP_PAD, HISTORY_SIZE, group.Name, active ? INK : WHITE, AWARD_GROUP_NAME, scale);
            _Text(AWARD_GROUP_CENTER, top + AWARD_GROUP_PAD + STEP, SECTION_SIZE, string.Format(AWARD_COUNT, group.Earned, group.Length),
                active ? INK : accent, AWARD_GROUP_SUM, Face.ExtraBold);
            float full = AWARD_GROUP_WIDTH - AWARD_GROUP_INSET * HALVES;
            _Box(start, top + AWARD_GROUP_METER, full, AWARD_GROUP_LINE, active ? _awardShadow : AWARD_EDGE, MUTED_ALPHA);
            _Box(start, top + AWARD_GROUP_METER, full * group.Earned / group.Length, AWARD_GROUP_LINE, active ? INK : accent);
            top += AWARD_GROUP_STEP;
        });
        if (!page.HasAwards) return;

        _ClearButton(page, top);
    }

    private void _ClearButton(ExtraPages page, int top)
    {
        if (page.CanClear) _Brush(GUIDE_X + AWARD_GROUP_GAP, top, AWARD_GROUP_WIDTH, AWARD_GROUP_HEIGHT, PAPER);
        _Text(GUIDE_X + AWARD_GROUP_WIDTH / HALVES, top + AWARD_GROUP_PAD, GROUP_SIZE, CLEAR_LIST,
            page.CanClear ? INK : QUIET, AWARD_GROUP_WIDTH, Face.ExtraBold);
    }

    private void _AwardCaption(ExtraPages page, uint accent)
    {
        if (page.Message != null || page.CanClear)
        {
            _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, page.Message ?? _ClearScope(page), accent, GUIDE_WIDTH, alignLeft: true);
            return;
        }

        var group = page.ActiveGroup;
        var label = group == page.AwardGroups[^STEP] ? AWARD_OPTIONAL : group.Name;
        var note = string.Format(AWARD_ORIGIN, label, string.Format(AWARD_COUNT, page.Row - group.Start + STEP, group.Length));
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, note, QUIET, AWARD_GROUP_WIDTH, Face.ExtraBold, true);
        var spacing = AWARD_WIDTH / (float)group.Length;
        _Box(AWARD_LEFT + spacing * CENTER, TRAIL_Y - STEP, AWARD_WIDTH - spacing, TRAIL_WEIGHT, AWARD_EDGE);
        void Point(int offset)
        {
            if (offset >= group.Length) return;

            int index = group.Start + offset;
            var x = AWARD_LEFT + (offset + CENTER) * spacing;
            _TrailRing(x, page.Earned[index], index == page.Row);
            Point(offset + STEP);
        }

        Point(ORIGIN);
    }

    private void _TrailRing(float x, bool earned, bool active)
    {
        var radius = active || earned ? TRAIL_R : TRAIL_SMALL;
        uint rim = active ? WHITE : PIN_STEEL;
        _Plate(x - radius, TRAIL_Y - radius, radius * HALVES, radius * HALVES,
            earned ? _awardHighlight : rim, earned ? _awardShadow : rim, radius: radius);
        var inner = radius - TRAIL_HOLE;
        _Plate(x - inner, TRAIL_Y - inner, inner * HALVES, inner * HALVES, PIN_INK, INK, radius: inner);
        if (!active) return;

        _Triangle(WHITE, x, TRAIL_Y - TRAIL_TIP,
            x - TRAIL_ARROW, TRAIL_Y - TRAIL_HEAD, x + TRAIL_ARROW, TRAIL_Y - TRAIL_HEAD);
    }

    private static void _ClickTrail(ExtraPages page, float x, float y)
    {
        if (page.CanClear || page.Message != null || Math.Abs(y - TRAIL_Y) > TRAIL_PAD) return;

        if (x is < AWARD_LEFT or >= AWARD_END) return;

        var group = page.ActiveGroup;
        page.SelectRow(group.Start + (int)((x - AWARD_LEFT) * group.Length / AWARD_WIDTH));
    }

    private static int _AwardFocus(ExtraPages page) => page.CanClear ? ORIGIN : page.Row - page.ScrollTop;
    private static int _AwardY(ExtraPages page, int offset) =>
        AWARD_TOP + offset * AWARD_STEP + (offset > _AwardFocus(page) ? FEATURE_HEIGHT - AWARD_HEIGHT : ORIGIN);

    private void _AwardRow(ExtraPages page, int offset)
    {
        int index = page.ScrollTop + offset;
        int top = _AwardY(page, offset);
        var item = page.Catalog[index];
        bool earned = page.Earned[index];
        if (offset == _AwardFocus(page))
        {
            _Feature(item, top, earned, page.AwardDetails[index]);
            return;
        }

        var muted = page.Crystal ? CRYSTAL_LABEL : AWARD_MUTED;
        var fill = earned ? _awardWon : _awardFace;
        _Plate(AWARD_LEFT, top, AWARD_WIDTH, AWARD_HEIGHT, fill, _awardBase, AWARD_TILT);
        _Box(AWARD_LEFT, top, SECTION_GAP, AWARD_HEIGHT, earned ? _awardStripe : AWARD_EDGE);
        _Medallion(AWARD_ICON, top + AWARD_CENTER, item.Icon, earned, THUMB, false);
        var numberY = _AwardTextTop(top, AWARD_HEIGHT, SECTION_SIZE) + (page.Crystal ? CRYSTAL_NUMBER_DROP : ORIGIN);
        _AwardHeading(AWARD_NUM, numberY, SECTION_SIZE,
            string.Format(AWARD_ID, item.Id), earned ? _awardActive : muted, AWARD_NUM_W, centered: true);
        _AwardHeading(AWARD_TEXT, _AwardTextTop(top, AWARD_HEIGHT, HISTORY_SIZE), HISTORY_SIZE, item.Title,
            earned ? WHITE : muted, AWARD_TITLE);
        _AwardState(AWARD_STATUS_X, top + AWARD_CENTER, earned);
    }

    private void _AwardState(int x, int y, bool earned)
    {
        const int radius = 13, size = radius * HALVES, stem = 5, notch = 2, tip = 6, rise = 4;
        if (earned)
        {
            _Plate(x - radius, y - radius, size, size, _awardHighlight, _awardStripe, radius: radius);
            _Stroke(x - tip, y, x - notch, y + rise, rise, INK);
            _Stroke(x - notch, y + rise, x + tip, y - rise, rise, INK);
            return;
        }

        _Plate(x - LOCK_RADIUS, y - LOCK_LOOP, LOCK_LOOP, LOCK_HEIGHT, AWARD_MUTED, AWARD_MUTED, radius: LOCK_RADIUS);
        _Plate(x - LOCK_RADIUS + LOCK_WEIGHT, y - LOCK_LOOP + LOCK_WEIGHT,
            LOCK_LOOP - LOCK_WEIGHT * HALVES, LOCK_LOOP, INK, INK, radius: LOCK_RADIUS);
        _Box(x - LOCK_HALF, y - LOCK_WEIGHT, LOCK_BODY, LOCK_HEIGHT, AWARD_MUTED);
        _Box(x - STEP, y + STEP, LOCK_WEIGHT, stem, INK);
    }

    private static bool _HitRow(ExtraPages page, int offset, float y)
    {
        var delta = y - _AwardY(page, offset);
        return delta >= ORIGIN && delta < (offset == _AwardFocus(page) ? FEATURE_HEIGHT : AWARD_HEIGHT);
    }

    private static SDL_Scancode _ClickAchievement(ExtraPages page, float x, float y)
    {
        if (!page.Browsing) return SDL_SCANCODE_UNKNOWN;

        if (!_InList(x, y))
        {
            _ClickTrail(page, x, y);
            return SDL_SCANCODE_UNKNOWN;
        }

        if (x < GUIDE_X + AWARD_GROUP_WIDTH + AWARD_GROUP_GAP)
        {
            var group = (int)(y - AWARD_TOP) / AWARD_GROUP_STEP;
            if ((y - AWARD_TOP) % AWARD_GROUP_STEP >= AWARD_GROUP_HEIGHT) return SDL_SCANCODE_UNKNOWN;

            if (group < page.AwardGroups.Length) page.SelectRow(page.AwardGroups[group].Start);
            else if (page.HasAwards)
            {
                page.SelectRow(page.Catalog.Length);
                return SDL_SCANCODE_RETURN;
            }

            return SDL_SCANCODE_UNKNOWN;
        }

        if (x >= AWARD_END)
        {
            var group = page.ActiveGroup;
            var row = (int)((y - AWARD_TOP) / TRACK_H * group.Length);
            page.SelectRow(group.Start + row);
        }
        else if (x >= AWARD_LEFT)
        {
            int offset = Array.FindIndex(AWARD_OFFSETS, i => _HitRow(page, i, y));
            if (offset >= ORIGIN) page.SelectRow(page.ScrollTop + offset);
        }

        return SDL_SCANCODE_UNKNOWN;
    }

    private void _Cup(int x, int y, uint color)
    {
        Array.ForEach(CORNERS, side =>
        {
            var outer = x + side * CUP_HANDLE;
            var inner = x + side * CUP_FLARE;
            var elbow = x + side * CUP_ELBOW;
            _Stroke(inner, y - CUP_GRIP, outer, y - CUP_GRIP, CUP_LINE, color);
            _Stroke(outer, y - CUP_GRIP, outer, y - CUP_BEND, CUP_LINE, color);
            _Stroke(outer, y - CUP_BEND, elbow, y - CUP_DIP, CUP_LINE, color);
            _Stroke(elbow, y - CUP_DIP, inner, y - CUP_JOIN, CUP_LINE, color);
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
