namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string ACHIEVEMENTS_LABEL = "Achievements", CONSTRUCTION_LABEL = "UNDER CONSTRUCTION";
    private const int SIGN_Y = 308, SIGN_HEIGHT = 176, SIGN_TITLE_Y = 375, SIGN_SIZE = 36;
    private const int STRIPE_WIDTH = 14, STRIPE_GAP = 11, STRIPE_HEIGHT = 10, STRIPE_COUNT = 7, STRIPE_LEAN = -7;
    private const int STRIPE_TOP = 340, STRIPE_BOTTOM = 443;

    private const string CLEAR_AWARDS = "Clear", CLEAR_TITLE = "Clear achievements?";
    private const string CLEAR_SCOPE = "Only Rise of Lyric achievements will be cleared.";
    private const string CLEAR_WARNING = "Delete qualifying saves in-game first or they will unlock the rewards again.";
    private const string AWARD_NOTE = "Rewards carry over to new games. Check Completion Tracker for your remaining goals.";
    private const string AWARD_LOCKED = "LOCKED", AWARD_EARNED = "UNLOCKED", AWARD_REWARD = "Reward   /   ";
    private const int AWARD_TOP = 230, AWARD_HEIGHT = 140, AWARD_GAP = 15, AWARD_LEFT = GUIDE_X + 111;
    private const int AWARD_WIDTH = GUIDE_WIDTH - 138, AWARD_TEXT = 26, AWARD_PAD = 18, AWARD_TASK = 58;
    private const int AWARD_PRIZE = 94, AWARD_STATUS = GUIDE_X + GUIDE_WIDTH - 90, AWARD_ICON = GUIDE_X + 55;

    private const int CUP_RIM = 18, CUP_TOP = 23, CUP_BOWL = 20, CUP_ROUND = 6, CUP_TIP = 8, CUP_BASE_Y = 19;
    private const int CUP_FOOT = 15, CUP_WEIGHT = 5, CUP_HANDLE = 28, CUP_FLARE = 11, CUP_DIP = 10;
    private const int SIGN_CENTER = GUIDE_X + GUIDE_WIDTH / HALVES, STRIPE_PITCH = STRIPE_WIDTH + STRIPE_GAP;
    private const int STRIPE_START = SIGN_CENTER - (STRIPE_COUNT * STRIPE_PITCH - STRIPE_GAP) / HALVES;
    private static readonly int[] STRIPES = Enumerable.Range(ORIGIN, STRIPE_COUNT).ToArray();

    private void _DrawAchievements(ExtraPages page, uint accent)
    {
        if (!Game.All[page.GameIndex].WiiU)
        {
            _Construction(accent);
            return;
        }

        void Award(int top, MovementReward reward)
        {
            var locked = reward.Locked(page.Awards);
            var color = locked ? QUIET : accent;
            _Box(GUIDE_X, top, GUIDE_WIDTH, AWARD_HEIGHT, INK, PANEL_ALPHA);
            _Box(GUIDE_X, top, SECTION_GAP, AWARD_HEIGHT, color);
            _Cup(AWARD_ICON, top + AWARD_HEIGHT / HALVES, color);
            _Text(AWARD_LEFT, top + AWARD_PAD, AWARD_TEXT, reward.Title, locked ? WHITE : PAPER, AWARD_WIDTH, Face.BlackItalic, true);
            _Text(AWARD_LEFT, top + AWARD_TASK, HISTORY_SIZE, reward.Task, QUIET, AWARD_WIDTH, alignLeft: true);
            _Text(AWARD_LEFT, top + AWARD_PRIZE, SECTION_SIZE, AWARD_REWARD + reward.Label, color,
                AWARD_WIDTH - RANGE_W, Face.ExtraBold, true);
            _Text(AWARD_STATUS, top + AWARD_PRIZE, SECTION_SIZE, locked ? AWARD_LOCKED : AWARD_EARNED,
                color, RANGE_W, Face.ExtraBold);
        }

        Award(AWARD_TOP, MovementReward.HUB);
        Award(AWARD_TOP + AWARD_HEIGHT + AWARD_GAP, MovementReward.STAGE);
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, page.Message ?? AWARD_NOTE, page.Message == null ? QUIET : accent,
            GUIDE_WIDTH, alignLeft: true);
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
