using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string MILESTONES_LABEL = "Achievements", TARGET_LABEL = "Reach {0}% on one save";
    private const string EARNED = "Earned", GOAL_LEFT = "{0}% to go", LOCKED_LABEL = "Locked";
    private const string CURRENT_SCORE = "Highest current save: {0}%";
    private const string SAVE_ERROR = "Could not access local achievements. Check file permissions.";
    private const string MILESTONE_INFO = "Earned achievements stay unlocked even if you restore an older save.";
    private const string UNLOCK = "{0}   /   {1}% achievement unlocked";
    private const string UNLOCK_MANY = "{0}   /   {1} achievements unlocked up to {2}%";
    private const int EARNED_X = 1100, GOAL_BAR_X = 670, GOAL_BAR_W = 300, GOAL_BAR_Y = 26, GOAL_BAR_H = 6, REPORT_Y = 529;
    private const int ALERT_WIDTH = 740, ALERT_H = 49, ALERT_SIZE = 18, ALERT_Y = 576;
    private const int NOTICE_X = 740, NOTICE_W = 490, NOTICE_Y = 166;
    private const ulong ALERT_MS = 6000;
    private string? _unlocked;
    private ulong _until;
    private bool ShowingUnlock => _unlocked != null && SDL_GetTicks() < _until;

    internal void Notify(Game game, Achievements progress)
    {
        if (progress.Unlocked == ORIGIN) return;

        _unlocked = progress.Unlocked == STEP
            ? string.Format(UNLOCK, game.Name, progress.Best)
            : string.Format(UNLOCK_MANY, game.Name, progress.Unlocked, progress.Best);
        _until = SDL_GetTicks() + ALERT_MS;
    }

    private void _DrawUnlock()
    {
        if (!ShowingUnlock || _unlocked == null || Page is not (Page.Games or Page.Extras)) return;

        if (Page == Page.Extras)
        {
            _Viewport(_layout.Left, _layout.Top);
            _Box(NOTICE_X, NOTICE_Y, NOTICE_W, ALERT_H, PAPER);
            _Text(NOTICE_X + NOTICE_W / HALVES, NOTICE_Y + HISTORY_PAD, ALERT_SIZE, _unlocked, INK, NOTICE_W - TABLE_PAD, Face.ExtraBold);
            return;
        }

        _Viewport(_layout.Left, _layout.FooterOffset);
        int x = (WIDTH - ALERT_WIDTH) / HALVES;
        _Box(x, ALERT_Y, ALERT_WIDTH, ALERT_H, PAPER);
        _Text(WIDTH / HALVES, ALERT_Y + HISTORY_PAD, ALERT_SIZE, _unlocked, INK, ALERT_WIDTH - TABLE_PAD, Face.ExtraBold);
    }

    private void _DrawAchievements(Achievements progress, uint accent)
    {
        int row = ORIGIN;
        Array.ForEach(Achievements.GOALS, target =>
        {
            int y = HISTORY_Y + row++ * HISTORY_STEP;
            bool earned = progress.Best >= target;
            uint color = earned ? accent : QUIET;
            int current = Math.Max(progress.Best, progress.Saved ?? ORIGIN);
            string left = progress.Saved == null ? LOCKED_LABEL : string.Format(GOAL_LEFT, target - current);
            _Box(GUIDE_X, y, GUIDE_WIDTH, HISTORY_H, INK, PANEL_ALPHA);
            _Text(HISTORY_X, y + HISTORY_PAD, HISTORY_SIZE, string.Format(TARGET_LABEL, target), WHITE, alignLeft: true);
            _Box(GOAL_BAR_X, y + GOAL_BAR_Y, GOAL_BAR_W, GOAL_BAR_H, QUIET, MUTED_ALPHA);
            _Box(GOAL_BAR_X, y + GOAL_BAR_Y, GOAL_BAR_W * Math.Min(current, target) / target, GOAL_BAR_H, color);
            _Text(EARNED_X, y + HISTORY_PAD, HISTORY_SIZE, earned ? EARNED : left, color, face: Face.ExtraBold);
        });
        var summary = progress.Saved == null ? NO_PROGRESS : string.Format(CURRENT_SCORE, progress.Saved);
        _Text(GUIDE_X, REPORT_Y, HISTORY_SIZE, summary, WHITE, GUIDE_WIDTH, Face.ExtraBold, true);
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, progress.WriteFailed ? SAVE_ERROR : MILESTONE_INFO, QUIET, GUIDE_WIDTH, alignLeft: true);
    }
}
