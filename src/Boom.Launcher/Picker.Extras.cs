using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ExtraPages? Extras { get; set; }
    private const string SECTION_LABEL = "Section", TRACKER = "Completion Tracker";
    private const string SLOT_LABEL = "File {0}", EMPTY_FILE = "--", SCORE_FORMAT = "{0:0.00}%";
    private const string NO_PROGRESS = "No readable save for this file.";
    private const string GOAL_FORMAT = "{0:N0} / {1:N0}", WEIGHT_FORMAT = "{0}%", REMAINING = "{0:N0} left";
    private const string CATEGORY_LABEL = "CATEGORY", SHARE_LABEL = "WEIGHT", TOTAL_LABEL = "SAVED / GOAL", LEFT_LABEL = "REMAINING";
    private const string COMPLETE_LABEL = "Complete", TRACKER_NOTE = "Based on the last save. Story progress uses milestones. Rings count across all stages.";
    private const int SECTION_Y = 107, SECTION_H = 42, SECTION_SIZE = 18, SECTION_GAP = 6, SECTION_PAD = 9;
    private const int SUBTITLE_Y = 172, SUBTITLE_SIZE = 31, FILE_X = 308, FILE_TOP = 239, FILE_W = 186, FILE_H = 83;
    private const int FILE_GAP = 9, SLOT_LABEL_Y = 11, SCORE_Y = 36, SCORE_SIZE = 26;
    private const int TABLE_X = 522, TABLE_Y = 233, TABLE_W = 702, TABLE_H = 353, TABLE_PAD = 20;
    private const int COL_NAME = 542, COL_COUNT = 873, COL_WEIGHT = 1025, COL_LEFT = 1149;
    private const int COL_NAME_W = 232, COL_COUNT_W = 147, COL_WEIGHT_W = 84, COL_LEFT_W = 132;
    private const int HEAD_Y = 249, HEAD_SIZE = 14, DATA_Y = 282, DATA_SIZE = 18, DATA_STEP = 43;
    private const int FILL_Y = 28, FILL_HEIGHT = 3, NOTE_TOP = 602, EMPTY_PROGRESS_Y = 394;
    private const byte PANEL_ALPHA = 229, MUTED_ALPHA = 84;

    private static string _SectionLabel(ExtraSection section) => section switch
    {
        ExtraSection.Progress => TRACKER,
        ExtraSection.Achievements => ACHIEVEMENTS_LABEL,
        ExtraSection.Backups => BACKUPS_LABEL,
        _ => ADVANCED_LABEL
    };

    private void _DrawExtras(ExtraPages extra, int selected, GameFiles? files, int scale)
    {
        var accent = _Accent(selected);
        if (extra.Current == ExtraSection.Improvement)
        {
            _Chevron(GUIDE_X + LIST_INSET, SECTION_Y + SECTION_H / HALVES, -ADVANCE, accent);
            _Text(GUIDE_X + SECTION_H, SECTION_Y + SECTION_PAD, SECTION_SIZE, ADVANCED_LABEL,
                accent, GUIDE_WIDTH - SECTION_H, Face.ExtraBold, true);
        }
        else _SectionTabs(extra, accent);

        _ExtrasHeading(selected, files);
        if (extra.Current == ExtraSection.Progress) _DrawTracker(extra, accent);
        else if (extra.Current == ExtraSection.Achievements) _DrawAchievements(extra, accent);
        else if (extra.Current == ExtraSection.Backups) _History(extra, accent);
        else _DrawImprovements(extra, accent, scale);
    }

    private void _SectionTabs(ExtraPages extra, uint accent)
    {
        var cell = GUIDE_WIDTH / extra.Sections.Length;
        var tab = ORIGIN;
        Array.ForEach(extra.Sections, section =>
        {
            int x = GUIDE_X + tab++ * cell;
            bool active = section == extra.Current;
            _Box(x, SECTION_Y, cell - SECTION_GAP, SECTION_H, active ? accent : INK, PANEL_ALPHA);
            _Text(x + (cell - SECTION_GAP) / HALVES, SECTION_Y + SECTION_PAD, SECTION_SIZE,
                _SectionLabel(section), active ? INK : WHITE, cell - TABLE_PAD, Face.ExtraBold);
        });
    }

    private static string _Score(LyricProgress? progress, bool accurate)
    {
        if (progress == null) return EMPTY_FILE;

        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return accurate ? string.Format(culture, SCORE_FORMAT, progress.AccuratePercentage)
            : string.Format(culture, SCORE_FORMAT, progress.Percentage);
    }

    private void _DrawTracker(ExtraPages extra, uint accent)
    {
        int slot = ORIGIN;
        Array.ForEach(extra.Progress, data =>
        {
            bool active = extra.Row == slot;
            int y = FILE_TOP + slot * (FILE_H + FILE_GAP);
            int center = FILE_X + FILE_W / HALVES;
            _Box(FILE_X, y, FILE_W, FILE_H, active ? PAPER : INK, PANEL_ALPHA);
            if (active) _Box(FILE_X, y, SECTION_GAP, FILE_H, accent);
            _Text(center, y + SLOT_LABEL_Y, DATA_SIZE, string.Format(SLOT_LABEL, ++slot), active ? INK : QUIET);
            _Text(center, y + SCORE_Y, SCORE_SIZE, _Score(data, extra.Values.Accurate), active ? INK : WHITE, FILE_W, Face.BlackItalic);
        });
        _Box(TABLE_X, TABLE_Y, TABLE_W, TABLE_H, INK, PANEL_ALPHA);
        if (extra.File is not { } snapshot)
        {
            _Text(TABLE_X + TABLE_W / HALVES, EMPTY_PROGRESS_Y, HEADING_SIZE, NO_PROGRESS, QUIET, TABLE_W - TABLE_PAD);
            return;
        }

        _Text(COL_NAME, HEAD_Y, HEAD_SIZE, CATEGORY_LABEL, accent, COL_NAME_W, Face.ExtraBold, true);
        _Text(COL_COUNT, HEAD_Y, HEAD_SIZE, TOTAL_LABEL, accent, COL_COUNT_W, Face.ExtraBold);
        _Text(COL_WEIGHT, HEAD_Y, HEAD_SIZE, SHARE_LABEL, accent, COL_WEIGHT_W, Face.ExtraBold);
        _Text(COL_LEFT, HEAD_Y, HEAD_SIZE, LEFT_LABEL, accent, COL_LEFT_W, Face.ExtraBold);
        int row = ORIGIN;
        Array.ForEach(snapshot.Goals, goal =>
        {
            int y = DATA_Y + row++ * DATA_STEP;
            var color = goal.Remaining == ORIGIN ? QUIET : accent;
            _Text(COL_NAME, y, DATA_SIZE, goal.Name, WHITE, COL_NAME_W, Face.ExtraBold, true);
            _Text(COL_COUNT, y, DATA_SIZE, string.Format(GOAL_FORMAT, goal.Count, goal.Target), WHITE, COL_COUNT_W);
            _Text(COL_WEIGHT, y, DATA_SIZE, string.Format(WEIGHT_FORMAT, goal.Weight), QUIET, COL_WEIGHT_W);
            _Text(COL_LEFT, y, DATA_SIZE, goal.Remaining == ORIGIN ? COMPLETE_LABEL : string.Format(REMAINING, goal.Remaining),
                color, COL_LEFT_W, Face.ExtraBold);
            int width = TABLE_W - TABLE_PAD * HALVES;
            _Box(COL_NAME, y + FILL_Y, width, FILL_HEIGHT, QUIET, MUTED_ALPHA);
            _Box(COL_NAME, y + FILL_Y, width * (goal.Target - goal.Remaining) / (float)goal.Target, FILL_HEIGHT, color);
        });
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, TRACKER_NOTE, QUIET, GUIDE_WIDTH, alignLeft: true);
    }

    private static SDL_Scancode _ClickExtra(ExtraPages extra, float x, float y)
    {
        var header = y >= SECTION_Y && y < SECTION_Y + SECTION_H;
        if (extra.Current == ExtraSection.Improvement)
            return header && x < GUIDE_X + GROUP_W ? SDL_SCANCODE_ESCAPE : _ClickImprovement(extra, x, y);

        var cell = GUIDE_WIDTH / extra.Sections.Length;
        if (header && x < GUIDE_X + cell * extra.Sections.Length)
            extra.Select((int)(x - GUIDE_X) / cell);
        else if (extra.Current == ExtraSection.Backups && x < GUIDE_X + GUIDE_WIDTH && y >= HISTORY_Y)
            return _ClickHistory(extra, x, y);

        if (extra.Current == ExtraSection.Progress && x >= FILE_X && x < FILE_X + FILE_W && y >= FILE_TOP)
        {
            int row = (int)(y - FILE_TOP) / (FILE_H + FILE_GAP);
            if (row < extra.Progress.Length && (y - FILE_TOP) % (FILE_H + FILE_GAP) < FILE_H) extra.SelectRow(row);
        }

        return SDL_SCANCODE_UNKNOWN;
    }
}
