using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string BACKUPS_LABEL = "Save Backups", RESTORE_LABEL = "Restore", RESTORE_TITLE = "Restore save data?";
    private const string RESTORE_ALL = "All three slots will be replaced. Current saves are backed up first.";
    private const string RESTORE_ONE = "This replaces your save. Current data is backed up first.";
    private const string NO_HISTORY = "No backups yet. Play and save to create one.";
    private const string GAME_RUNNING = "Return to Games before restoring a backup.";
    private const string NEED_GAME = "Import this game to manage its saves.";
    private const string TIMESTAMP = "{0:yyyy-MM-dd   HH:mm:ss.fff}", HISTORY_COUNT = "Files: {0}", CURRENT_DATA = "Current save";
    private const string BACKUP_NOTE = "The last five different saves are kept on this device, before and after play.";
    private const int HISTORY_Y = 235, HISTORY_STEP = 66, HISTORY_H = 58, HISTORY_PAD = 16;
    private const int HISTORY_X = 326, HISTORY_SIZE = 20, HISTORY_FILES = 801, HISTORY_STATUS = 1112;
    private const int RESTORE_HIT_WIDTH = 105;

    private static SDL_Scancode _ClickHistory(ExtraPages extra, float x, float y)
    {
        int row = (int)(y - HISTORY_Y) / HISTORY_STEP;
        int count = extra.Current == ExtraSection.Backups ? extra.Backups.Length : extra.Options.Length;
        if (row >= count || (y - HISTORY_Y) % HISTORY_STEP >= HISTORY_H) return SDL_SCANCODE_UNKNOWN;

        extra.SelectRow(row);
        if (extra.Current == ExtraSection.Options) return SDL_SCANCODE_RETURN;

        return extra.CanRestore && Math.Abs(x - HISTORY_STATUS) <= RESTORE_HIT_WIDTH ? SDL_SCANCODE_RETURN : SDL_SCANCODE_UNKNOWN;
    }

    private static string _Date(SaveBackup backup) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, TIMESTAMP, backup.SavedAt);

    private void _History(ExtraPages extra, uint accent)
    {
        int row = ORIGIN;
        Array.ForEach(extra.Backups, item =>
        {
            bool active = row == extra.Row;
            int y = HISTORY_Y + row++ * HISTORY_STEP;
            uint color = active ? INK : WHITE;
            _Box(GUIDE_X, y, GUIDE_WIDTH, HISTORY_H, active ? PAPER : INK, PANEL_ALPHA);
            if (active) _Box(GUIDE_X, y, SECTION_GAP, HISTORY_H, accent);
            _Text(HISTORY_X, y + HISTORY_PAD, HISTORY_SIZE, _Date(item), color, alignLeft: true);
            _Text(HISTORY_FILES, y + HISTORY_PAD, HISTORY_SIZE, string.Format(HISTORY_COUNT, item.FileCount), color);
            _Text(HISTORY_STATUS, y + HISTORY_PAD, HISTORY_SIZE, item.Current ? CURRENT_DATA : RESTORE_LABEL, color);
        });
        if (row == ORIGIN)
            _Text(GUIDE_X + GUIDE_WIDTH / HALVES, EMPTY_PROGRESS_Y, HEADING_SIZE,
                InGame
                    ? GAME_RUNNING
                    : extra.Bound
                        ? NO_HISTORY
                        : NEED_GAME, QUIET, GUIDE_WIDTH);
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, extra.Message ?? BACKUP_NOTE, extra.Message == null ? QUIET : accent,
            GUIDE_WIDTH, alignLeft: true);
    }

    private static MenuAction _ConfirmBackup(ExtraPages extra, SDL_Scancode key, int delta, bool confirm)
    {
        if (_Vertical(key) || _Horizontal(key)) extra.Accept = delta < ORIGIN;
        else extra.Resolve(confirm);
        return MenuAction.None;
    }

    private static SDL_Scancode _ClickBackup(ExtraPages extra, float x, float y)
    {
        if (_DialogAt(x, y) is not { } accept) return SDL_SCANCODE_UNKNOWN;

        extra.Accept = accept;
        return SDL_SCANCODE_RETURN;
    }
}
