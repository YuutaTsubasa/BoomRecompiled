namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string ACHIEVEMENTS_LABEL = "Achievements", CONSTRUCTION_LABEL = "UNDER CONSTRUCTION";
    private const int SIGN_Y = 308, SIGN_HEIGHT = 176, SIGN_TITLE_Y = 375, SIGN_SIZE = 36;
    private const int STRIPE_WIDTH = 14, STRIPE_GAP = 11, STRIPE_HEIGHT = 10, STRIPE_COUNT = 7, STRIPE_LEAN = -7;
    private const int STRIPE_TOP = 340, STRIPE_BOTTOM = 443;

    private const string SYNERGY_TITLE = "And this is where the Synergy started";
    private const string HEROES_TITLE = "The real heroes are the friends we make along the way.";
    private const string STORY_TASK = "Finish the story.", FULL_TASK = "Finish the game with 100% completion.";
    private const string CLEAR_AWARDS = "Clear", CLEAR_TITLE = "Clear achievements?";
    private const string CLEAR_SCOPE = "Only Rise of Lyric achievements will be cleared.";
    private const string CLEAR_WARNING = "Delete qualifying saves in-game first or they will unlock the rewards again.";
    private const string AWARD_NOTE = "Rewards carry over to new games. Check Completion Tracker for your remaining goals.";
    private const string AWARD_LOCKED = "LOCKED", AWARD_EARNED = "UNLOCKED", AWARD_REWARD = "Reward   /   ";
    private const int AWARD_TOP = 230, AWARD_HEIGHT = 140, AWARD_GAP = 15, AWARD_LEFT = GUIDE_X + 111;
    private const int AWARD_WIDTH = GUIDE_WIDTH - 138, AWARD_TEXT = 26, AWARD_PAD = 18, AWARD_TASK = 58;
    private const int AWARD_PRIZE = 94, AWARD_STATUS = GUIDE_X + GUIDE_WIDTH - 90, AWARD_ICON = GUIDE_X + 55;

    private void _DrawAchievements(ExtraPages page, uint accent)
    {
        if (!Game.All[page.GameIndex].WiiU)
        {
            _Construction(accent);
            return;
        }

        void Award(int top, string title, string task, string reward, bool locked)
        {
            uint color = locked ? QUIET : accent;
            _Box(GUIDE_X, top, GUIDE_WIDTH, AWARD_HEIGHT, INK, PANEL_ALPHA);
            _Box(GUIDE_X, top, SECTION_GAP, AWARD_HEIGHT, color);
            _Cup(AWARD_ICON, top + AWARD_HEIGHT / HALVES, color);
            _Text(AWARD_LEFT, top + AWARD_PAD, AWARD_TEXT, title, locked ? WHITE : PAPER, AWARD_WIDTH, Face.BlackItalic, true);
            _Text(AWARD_LEFT, top + AWARD_TASK, HISTORY_SIZE, task, QUIET, AWARD_WIDTH, alignLeft: true);
            _Text(AWARD_LEFT, top + AWARD_PRIZE, SECTION_SIZE, AWARD_REWARD + reward, color,
                AWARD_WIDTH - RANGE_W, Face.ExtraBold, true);
            _Text(AWARD_STATUS, top + AWARD_PRIZE, SECTION_SIZE, locked ? AWARD_LOCKED : AWARD_EARNED,
                color, RANGE_W, Face.ExtraBold);
        }

        Award(AWARD_TOP, SYNERGY_TITLE, STORY_TASK, HUB_LABEL, page.Locked(Improvement.HubRun));
        Award(AWARD_TOP + AWARD_HEIGHT + AWARD_GAP, HEROES_TITLE, FULL_TASK, STAGE_LABEL, page.Locked(Improvement.StageRun));
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, page.Message ?? AWARD_NOTE, page.Message == null ? QUIET : accent,
            GUIDE_WIDTH, alignLeft: true);
    }

    private void _Cup(int x, int y, uint color)
    {
        const int rim = 18, top = 23, bowl = 20, round = 6, tip = 8, baseY = 19, foot = 15, weight = 5;
        const int handle = 28, flare = 11, dip = 10;
        Array.ForEach(CORNERS, side =>
        {
            int outer = x + side * handle, inner = x + side * flare;
            _Stroke(inner, y - rim, outer, y - rim, weight, color);
            _Stroke(outer, y - rim, outer, y - dip, weight, color);
            _Stroke(outer, y - dip, inner, y, weight, color);
        });
        _Plate(x - rim, y - top, rim * HALVES, bowl, color, color, radius: round);
        _Triangle(color, x - rim, y - dip, x + rim, y - dip, x, y + tip);
        _Stroke(x, y, x, y + baseY, weight, color);
        _Stroke(x - foot, y + baseY, x + foot, y + baseY, weight, color);
    }

    private void _Construction(uint accent)
    {
        const int center = GUIDE_X + GUIDE_WIDTH / HALVES;
        const int pitch = STRIPE_WIDTH + STRIPE_GAP;
        const int start = center - (STRIPE_COUNT * pitch - STRIPE_GAP) / HALVES;
        _Box(GUIDE_X, SIGN_Y, GUIDE_WIDTH, SIGN_HEIGHT, INK, PANEL_ALPHA);
        Array.ForEach(Enumerable.Range(ORIGIN, STRIPE_COUNT).ToArray(), i =>
        {
            int x = start + pitch * i;
            _Plate(x, STRIPE_TOP, STRIPE_WIDTH, STRIPE_HEIGHT, accent, accent, STRIPE_LEAN);
            _Plate(x, STRIPE_BOTTOM, STRIPE_WIDTH, STRIPE_HEIGHT, accent, accent, STRIPE_LEAN);
        });
        _Text(center, SIGN_TITLE_Y, SIGN_SIZE, CONSTRUCTION_LABEL, PAPER, GUIDE_WIDTH, Face.BlackItalic);
    }
}
